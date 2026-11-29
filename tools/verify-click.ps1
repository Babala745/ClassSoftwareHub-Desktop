# CSH sidebar REAL-CLICK verification (ASCII only - PS 5.1 reads ANSI)
# Sends a genuine mouse click to the sidebar strip, so the real pointer
# path (Strip_PointerPressed -> Strip_PointerReleased -> Expand) is exercised.
# The cursor is restored right after, so the user's pointer is not hijacked.
param([switch]$SkipBuild)

$ErrorActionPreference = 'Continue'
$root = 'C:\Users\Administrator\Desktop\CSH-1.3.0-Work\ClassSoftwareHub-1.3.0-Source'
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
$exe = 'E:\ClassSoftwareHub-Build\bin\ClassSoftwareHub.Desktop\x64\Debug\net10.0-windows10.0.26100.0\win-x64\ClassSoftwareHub.exe'
$fail = 0
function Say($ok, $msg) { $t = if ($ok) { 'PASS' } else { 'FAIL' }; if (-not $ok) { $script:fail++ }; Write-Host "[$t] $msg" }

if (-not $SkipBuild) {
    Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Stop-Process -Force
    Push-Location $root
    $out = & $dotnet build ClassSoftwareHub-Desktop.sln -c Debug -p:Platform=x64 --nologo -v:q 2>&1
    $code = $LASTEXITCODE
    Pop-Location
    $errs = @($out | Select-String ': error').Count
    Say ($code -eq 0 -and $errs -eq 0) "Debug build exit=$code error=$errs"
    if ($errs -gt 0) { $out | Select-String ': error' | Select-Object -First 10 | ForEach-Object { Write-Host "   $_" } }
}

Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class W3 {
    public delegate bool EP(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EP cb, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr p, EP cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    public static IntPtr FindSidebar(uint pid, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid) {
                var t = new StringBuilder(256); GetWindowText(h, t, 256);
                if (t.ToString() == title) { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static IntPtr[] InputSites(IntPtr parent) {
        var res = new List<IntPtr>();
        EnumChildWindows(parent, (h, l) => {
            var c = new StringBuilder(256); GetClassName(h, c, 256);
            if (c.ToString() == "InputSiteWindowClass") res.Add(h);
            return true;
        }, IntPtr.Zero);
        return res.ToArray();
    }
    // Real click at screen point, then restore the cursor where it was.
    public static void ClickAt(int x, int y) {
        var old = new POINT(); GetCursorPos(out old);
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(150);
        mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
        System.Threading.Thread.Sleep(60);
        mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
        System.Threading.Thread.Sleep(150);
        SetCursorPos(old.X, old.Y);
    }
}
"@

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

function Get-ElmCount([IntPtr]$hwnd) {
    try {
        $best = -1
        foreach ($s in [W3]::InputSites($hwnd)) {
            $e = [System.Windows.Automation.AutomationElement]::FromHandle($s)
            if (-not $e) { continue }
            $n = $e.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.Condition]::TrueCondition).Count
            if ($n -gt $best) { $best = $n }
        }
        return $best
    } catch { return -1 }
}

# ── launch ──
Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
([wmiclass]'Win32_Process').Create('"' + $exe + '"', (Split-Path $exe), $null) | Out-Null
Start-Sleep -Seconds 9

$p = Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Say $false 'app did not start'; exit 1 }
Write-Host "PID=$($p.Id)"

$sideTitle = [string][char]0x5DE5 + [char]0x5177 + [char]0x4FA7 + [char]0x8FB9 + [char]0x680F
$side = [W3]::FindSidebar([uint32]$p.Id, $sideTitle)
if ($side -eq [IntPtr]::Zero) { Say $false 'sidebar window not found'; exit 1 }

$r = New-Object W3+RECT
[W3]::GetWindowRect($side, [ref]$r) | Out-Null
$w0 = $r.R - $r.L; $h0 = $r.B - $r.T
$cx = [int]($r.L + $w0 / 2); $cy = [int]($r.T + $h0 / 2)
$n0 = Get-ElmCount $side
Write-Host ("   collapsed: size={0}x{1} at ({2},{3}) elms={4}" -f $w0, $h0, $r.L, $r.T, $n0)

# ── REAL CLICK on the strip ──
# The strip only reacts once the sidebar has settled against the screen edge.
# A click that lands while the app is still animating in does nothing, so retry.
$expanded = $false
for ($attempt = 1; $attempt -le 5 -and -not $expanded; $attempt++) {
    Start-Sleep -Milliseconds 900
    $r0 = New-Object W3+RECT
    [W3]::GetWindowRect($side, [ref]$r0) | Out-Null
    $cx = [int]($r0.L + ($r0.R - $r0.L) / 2)
    $cy = [int]($r0.T + ($r0.B - $r0.T) / 2)
    Write-Host "   REAL CLICK attempt $attempt at ($cx,$cy)"
    [W3]::ClickAt($cx, $cy)
    Start-Sleep -Milliseconds 1800
    $r2 = New-Object W3+RECT
    [W3]::GetWindowRect($side, [ref]$r2) | Out-Null
    $expanded = (($r2.R - $r2.L) -gt 60)
}
$cur = New-Object W3+POINT
[W3]::GetCursorPos([ref]$cur) | Out-Null
Write-Host ("   cursor now at ({0},{1})" -f $cur.X, $cur.Y)
$w1 = $r2.R - $r2.L; $h1 = $r2.B - $r2.T
$n1 = Get-ElmCount $side
Write-Host ("   after click: size={0}x{1} at ({2},{3}) elms={4}" -f $w1, $h1, $r2.L, $r2.T, $n1)

Say ($n1 -gt 20) ("REAL CLICK expands sidebar (elms {0} -> {1})" -f $n0, $n1)
Say ($w1 -gt 60) ("sidebar window resized ({0}x{1})" -f $w1, $h1)

# ── REAL CLICK the footer collapse button (AutomationId = FoldButton) ──
if ($n1 -gt 20) {
    $btn = $null
    foreach ($s2 in [W3]::InputSites($side)) {
        $e = [System.Windows.Automation.AutomationElement]::FromHandle($s2)
        if (-not $e) { continue }
        $c = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'FoldButton')
        $b = $e.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
        if ($b) { $btn = $b; break }
    }
    $bx = -1; $by = -1
    if ($btn) {
        $br = $btn.Current.BoundingRectangle
        if (-not [double]::IsNaN($br.X) -and $br.Width -gt 0) {
            $bx = [int]($br.X + $br.Width / 2); $by = [int]($br.Y + $br.Height / 2)
        }
    }
    if ($bx -ge 0) {
        Write-Host ("   REAL CLICK FoldButton at ({0},{1})" -f $bx, $by)
        [W3]::ClickAt($bx, $by)
        Start-Sleep -Milliseconds 1800
        $n2 = Get-ElmCount $side
        $r4 = New-Object W3+RECT
        [W3]::GetWindowRect($side, [ref]$r4) | Out-Null
        Write-Host ("   after FoldButton click: size={0}x{1} elms={2}" -f ($r4.R-$r4.L), ($r4.B-$r4.T), $n2)
        Say ($n2 -lt $n1) ("REAL CLICK on FoldButton collapses sidebar (elms {0} -> {1})" -f $n1, $n2)
    } else {
        Write-Host "   FoldButton not found or has no rect"
        Say $false 'FoldButton not located'
    }
}

# ── log check ──
$logRoot = Join-Path $env:LOCALAPPDATA 'ClassSoftwareHub\logs'
$latest = Get-ChildItem -LiteralPath $logRoot -Directory | Sort-Object LastWriteTime -Desc | Select-Object -First 1
$log = Join-Path $latest.FullName 'app.log'
if (Test-Path $log) {
    $lines = @(Get-Content -LiteralPath $log)
    $errs = @($lines | Select-String -Pattern 'ERROR|FATAL|Unhandled' | Select-Object -First 5)
    Say ($errs.Count -eq 0) 'log has no ERROR/FATAL'
    $errs | ForEach-Object { Write-Host "   $_" }
    Write-Host "   --- sidebar log lines ---"
    $lines | Select-String -Pattern 'sidebar' | Select-Object -Last 6 | ForEach-Object { Write-Host "   $_" }
}

Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Host ''
if ($fail -eq 0) { Write-Host 'CLICK VERIFY: ALL PASS'; exit 0 } else { Write-Host "CLICK VERIFY: $fail FAILED"; exit 1 }
