using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClassSoftwareHub.Desktop.Data;

/// <summary>
/// 进程探测公共层：白板专杀与程序专杀共用（原两处各写一份，逐字重复）。
///
/// <para>⚠️ 可见窗口判定**不能**换成 <c>Process.MainWindowHandle != 0</c>：
/// 多进程程序（白板5 等）的主窗口未必挂在被扫的那个 pid 上。</para>
/// </summary>
internal static class ProcessProbe
{
    /// <summary>扫到的进程信息。</summary>
    internal readonly struct ProcInfo
    {
        public int Pid { get; init; }
        public string Name { get; init; }
        public string Path { get; init; }
        public bool HasWindow { get; init; }
    }

    /// <summary>
    /// 扫一遍进程表，返回命中 <paramref name="match"/> 的那些。
    /// 单个进程读不到就跳过，不让整轮扫描失败。
    /// </summary>
    internal static List<ProcInfo> Scan(Func<string, bool> match)
    {
        var list = new List<ProcInfo>();

        Process[] all;
        try { all = Process.GetProcesses(); }
        catch { return list; }

        foreach (var p in all)
        {
            try
            {
                var name = p.ProcessName;
                if (!match(name)) continue;

                var path = "";
                try { path = p.MainModule?.FileName ?? ""; } catch { /* 权限不够就是空 */ }

                list.Add(new ProcInfo
                {
                    Pid = p.Id,
                    Name = name,
                    Path = path,
                    HasWindow = HasVisibleWindow(p.Id),
                });
            }
            catch { /* 单个进程读不到就跳过 */ }
            finally { p.Dispose(); }
        }
        return list;
    }

    /// <summary>该进程有没有可见的顶层窗口。</summary>
    internal static bool HasVisibleWindow(int pid)
    {
        var found = false;
        try
        {
            _ = EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var wpid);
                if (wpid != pid) return true;
                if (IsWindowVisible(hwnd)) { found = true; return false; }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
