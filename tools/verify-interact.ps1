# CSH sidebar interaction test - REAL CLICKS on module buttons and flyouts.
# ASCII only (PS 5.1 reads ANSI). Usage:
#   powershell.exe -ExecutionPolicy Bypass -NoProfile -File tools\verify-interact.ps1 [-SkipBuild]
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
    Say ($code -eq 0 -and $errs -eq 0) "build exit=$code error=$errs"
    if ($errs -gt 0) { $out | Select-String ': error' | Select-Object -First 10 | ForEach-Object { Write-Host "   $_" } }
}

Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class W4 {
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
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    public static IntPtr FindByTitle(uint pid, string title) {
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
    public static List<string> AllWindows(uint pid) {
        var res = new List<string>();
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid) {
                var t = new StringBuilder(256); GetWindowText(h, t, 256);
                var c = new StringBuilder(256); GetClassName(h, c, 256);
                res.Add(c.ToString() + "|" + t.ToString() + "|" + h.ToInt64());
            }
            return true;
        }, IntPtr.Zero);
        return res;
    }
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    public static void Escape() {
        keybd_event(0x1B, 0, 0, IntPtr.Zero);   // VK_ESCAPE down
        System.Threading.Thread.Sleep(60);
        keybd_event(0x1B, 0, 2, IntPtr.Zero);   // up
        System.Threading.Thread.Sleep(400);
    }
    public static void Wheel(int x, int y, int notches) {
        var old = new POINT(); GetCursorPos(out old);
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(120);
        mouse_event(0x0800, 0, 0, (uint)(notches * 120), IntPtr.Zero);   // MOUSEEVENTF_WHEEL
        System.Threading.Thread.Sleep(250);
        SetCursorPos(old.X, old.Y);
    }
    public static void ClickAt(int x, int y) {
        var old = new POINT(); GetCursorPos(out old);
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(180);
        mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
        System.Threading.Thread.Sleep(70);
        mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
        System.Threading.Thread.Sleep(180);
        SetCursorPos(old.X, old.Y);
    }
}
"@
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

function Get-SideEl([IntPtr]$hwnd) {
    $best = $null; $bestN = -1
    foreach ($s in [W4]::InputSites($hwnd)) {
        try {
            $e = [System.Windows.Automation.AutomationElement]::FromHandle($s)
            if (-not $e) { continue }
            $n = $e.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.Condition]::TrueCondition).Count
            if ($n -gt $bestN) { $bestN = $n; $best = $e }
        } catch {}
    }
    return $best
}
function Get-PopupCount([uint32]$procId) {
    $n = 0
    foreach ($w in [W4]::AllWindows($procId)) { if ($w -like '*PopupWindowSiteBridge*') { $n++ } }
    return $n
}
function Get-PopupTexts([uint32]$procId) {
    $set = @{}
    foreach ($w in [W4]::AllWindows($procId)) {
        if ($w -notlike '*PopupWindowSiteBridge*') { continue }
        $parts = $w -split '\|'
        try {
            $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][int64]$parts[2])
            if (-not $el) { continue }
            foreach ($e in $el.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.Condition]::TrueCondition)) {
                try { if ($e.Current.Name) { $set[$e.Current.Name] = $true } } catch {}
            }
        } catch {}
    }
    return $set
}
function Get-TextMap([IntPtr]$hwnd) {
    $map = @{}
    $el = Get-SideEl $hwnd
    if (-not $el) { return $map }
    foreach ($e in $el.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition)) {
        try {
            if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text -and $e.Current.Name) {
                $r = $e.Current.BoundingRectangle
                if (-not [double]::IsNaN($r.X) -and $r.Width -gt 0) { $map[$e.Current.Name] = $r }
            }
        } catch {}
    }
    return $map
}
function Click-Text([IntPtr]$hwnd, [string]$label) {
    $m = Get-TextMap $hwnd
    if (-not $m.ContainsKey($label)) { return $false }
    $r = $m[$label]
    [W4]::ClickAt([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
    return $true
}

# ── launch ──
Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 800
([wmiclass]'Win32_Process').Create('"' + $exe + '"', (Split-Path $exe), $null) | Out-Null
Start-Sleep -Seconds 9
$p = Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Say $false 'app did not start'; exit 1 }
Write-Host "PID=$($p.Id)"

# Lock onto THIS instance's log folder now. Every later --csh-cmd call starts a
# second process, which opens its own log folder - reading "the newest folder"
# would then pick up that short-lived process instead of the live app.
$logRoot = Join-Path $env:LOCALAPPDATA 'ClassSoftwareHub\logs'
$mainLogDir = (Get-ChildItem -LiteralPath $logRoot -Directory | Sort-Object LastWriteTime -Desc | Select-Object -First 1).FullName
Write-Host "LOGDIR=$mainLogDir"

$sideTitle = [string][char]0x5DE5 + [char]0x5177 + [char]0x4FA7 + [char]0x8FB9 + [char]0x680F
$side = [W4]::FindByTitle([uint32]$p.Id, $sideTitle)
if ($side -eq [IntPtr]::Zero) { Say $false 'sidebar not found'; exit 1 }

# ── 1. expand by clicking the strip ──
# The strip only reacts once the sidebar has settled against the screen edge, and
# the first click can land while the window is still animating in. Retry until it
# really opens.
$expanded = $false
$r2 = New-Object W4+RECT
for ($attempt = 1; $attempt -le 5 -and -not $expanded; $attempt++) {
    Start-Sleep -Milliseconds 900
    $r = New-Object W4+RECT
    [W4]::GetWindowRect($side, [ref]$r) | Out-Null
    $cx = [int]($r.L + ($r.R - $r.L) / 2); $cy = [int]($r.T + ($r.B - $r.T) / 2)
    Write-Host ("   click attempt {0} at ({1},{2})" -f $attempt, $cx, $cy)
    [W4]::ClickAt($cx, $cy)
    Start-Sleep -Milliseconds 1800
    [W4]::GetWindowRect($side, [ref]$r2) | Out-Null
    $expanded = (($r2.R - $r2.L) -gt 60)
    if (-not $expanded) { Write-Host "   (not expanded yet, retrying)" }
}
Say $expanded ("click strip -> expanded ({0}x{1})" -f ($r2.R-$r2.L), ($r2.B-$r2.T))
if (-not $expanded) { Write-Host '   giving up on expansion'; exit 1 }

$map = Get-TextMap $side
Write-Host ("   visible labels: {0}" -f (($map.Keys | Sort-Object) -join ', '))

# ── 2. module buttons exist (scroll the tool area to reveal the lower ones) ──
function Scroll-Tools([IntPtr]$hwnd, [int]$notches) {
    $r = New-Object W4+RECT
    [W4]::GetWindowRect($hwnd, [ref]$r) | Out-Null
    # hover over the tool area (upper third of the panel), never the footer
    $x = [int]($r.L + ($r.R - $r.L) / 2)
    $y = [int]($r.T + 120)
    [W4]::Wheel($x, $y, $notches)
}
function Scroll-Find([IntPtr]$hwnd, [string]$label, [int]$maxSteps = 25) {
    for ($i = 0; $i -lt $maxSteps; $i++) {
        $m = Get-TextMap $hwnd
        if ($m.ContainsKey($label)) { return $i }
        Scroll-Tools $hwnd -1
        Start-Sleep -Milliseconds 260
    }
    $m = Get-TextMap $hwnd
    if ($m.ContainsKey($label)) { return $maxSteps }
    return -1
}
$lbPick = [string]([char]0x62BD) + [char]0x53F7
$lbSec  = [string]([char]0x5B89) + [char]0x5168 + [char]0x9879
# 模块短名随版本清单变：只断言"两个版本都有的"那几个
$lbTimer = [string]([char]0x8BA1) + [char]0x65F6
Say $map.ContainsKey($lbTimer) ("module label visible: {0}" -f $lbTimer)
Say $map.ContainsKey($lbPick) ("module label visible: {0}" -f $lbPick)

# scroll down to reveal the lower modules
$foundSec = $false; $foundPpt = $false
for ($i = 0; $i -lt 8; $i++) {
    Scroll-Tools $side -3
    Start-Sleep -Milliseconds 350
    $m = Get-TextMap $side
    if ($m.ContainsKey($lbSec)) { $foundSec = $true }
    if ($m.ContainsKey('PPT')) { $foundPpt = $true }
    if ($foundSec -and $foundPpt) { break }
}
Say $foundSec ("module label reachable by scroll: {0}" -f $lbSec)
Say $foundPpt ("module label reachable by scroll: PPT")

# ── 3 & 4. flyouts: click a module, then check the app's own log for the
#        "menu opened" line. The log is the authoritative signal - a WinUI3 Flyout
#        lives in a PopupWindowSiteBridge window that may stay alive after close,
#        so counting popup windows is not a reliable test.
function Get-SidebarLog {
    $f = Join-Path $mainLogDir 'app.log'
    if (-not (Test-Path $f)) { return @() }
    # the log is UTF-8; PS 5.1 Get-Content defaults to ANSI and would mangle it
    return @(Get-Content -LiteralPath $f -Encoding UTF8 -ErrorAction SilentlyContinue)
}

# Log literals must be built from code points: this .ps1 is UTF-8 without BOM and
# PS 5.1 reads it as ANSI, so any Chinese written here would be mojibake.
$lbSec = [string]([char]0x5B89) + [char]0x5168 + [char]0x9879
$menuOpened = [string]([char]0x83DC) + [char]0x5355 + [char]0x5DF2 + [char]0x5F39 + [char]0x51FA

# Security first: nothing is open yet, so the click cannot be blocked.
$steps = Scroll-Find $side $lbSec
if ($steps -lt 0) {
    $m = Get-TextMap $side
    Write-Host ("   labels now: {0}" -f (($m.Keys | Sort-Object) -join ', '))
    Say $false 'security label not reachable'
} else {
    Write-Host "   security label found after $steps scrolls"
    Click-Text $side $lbSec | Out-Null
    Start-Sleep -Milliseconds 1800
    $hit = @(Get-SidebarLog | Where-Object { $_.Contains($menuOpened) })
    $hit | Select-Object -Last 1 | ForEach-Object { Write-Host "   LOG: $_" }
    Say ($hit.Count -gt 0) 'security flyout opened (log says so)'
}

# Collapse via the command channel: that path now closes every flyout, so the next
# module click cannot be blocked by the panel we just opened.
& $exe --csh-cmd sidebar-collapse | Out-Null
Start-Sleep -Milliseconds 1400
& $exe --csh-cmd sidebar-expand | Out-Null
Start-Sleep -Milliseconds 1600

$steps2 = Scroll-Find $side 'PPT'
if ($steps2 -lt 0) {
    Say $false 'PPT label not reachable'
} else {
    Write-Host "   PPT label found after $steps2 scrolls"
    Click-Text $side 'PPT' | Out-Null
    Start-Sleep -Milliseconds 1800
    $hit2 = @(Get-SidebarLog | Where-Object { $_.Contains($menuOpened) -and $_.Contains('PPT') })
    $hit2 | Select-Object -Last 1 | ForEach-Object { Write-Host "   LOG: $_" }
    Say ($hit2.Count -gt 0) 'PPT flyout opened (log says so)'
}

# ── 5. config files written by the running app ──
$dir = Join-Path $env:LOCALAPPDATA 'ClassSoftwareHub'
foreach ($f in 'settings.json','version-history.json') {
    $fp = Join-Path $dir $f
    Say (Test-Path $fp) ("config file present: {0}" -f $f)
}
# no leftover .tmp from the atomic write
$tmps = @(Get-ChildItem -LiteralPath $dir -Filter '*.tmp' -ErrorAction SilentlyContinue)
Say ($tmps.Count -eq 0) ("no leftover .tmp files ({0})" -f $tmps.Count)

# ── log ──
$log = Join-Path $mainLogDir 'app.log'
$lines = @(Get-Content -LiteralPath $log)
$errs = @($lines | Select-String -Pattern 'ERROR|FATAL|Unhandled' | Select-Object -First 6)
Say ($errs.Count -eq 0) 'log has no ERROR/FATAL'
$errs | ForEach-Object { Write-Host "   $_" }

Get-Process ClassSoftwareHub -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Host ''
if ($fail -eq 0) { Write-Host 'INTERACT VERIFY: ALL PASS'; exit 0 } else { Write-Host "INTERACT VERIFY: $fail FAILED"; exit 1 }
