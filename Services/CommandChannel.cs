using System;
using System.Globalization;
using System.IO;
using System.Text;
using ClassSoftwareHub.Desktop.Core;

namespace ClassSoftwareHub.Desktop.Services;

/// <summary>
/// 命令行控制通道：让外部程序（自动化脚本 / 无障碍工具）能指挥已在运行的实例。
///
/// <para>用法：<c>ClassSoftwareHub.exe --csh-cmd &lt;命令&gt; [参数]</c></para>
/// <list type="bullet">
///   <item><description><c>sidebar-expand</c> — 展开侧边栏</description></item>
///   <item><description><c>sidebar-collapse</c> — 收起侧边栏</description></item>
///   <item><description><c>sidebar-show</c> — 显示侧边栏</description></item>
///   <item><description><c>sidebar-hide</c> — 隐藏侧边栏</description></item>
///   <item><description><c>sidebar-modules</c> — 重建模块按钮（输出当前模块清单）</description></item>
///   <item><description><c>sidebar-toggle</c> — 展开/收起切换</description></item>
///   <item><description><c>ping</c> — 只探活，什么都不做</description></item>
/// </list>
///
/// <para>机制与 <see cref="AppLinks"/> 相同：第二个进程把命令写进文件、敲一下叫醒事件就退出，
/// 第一个实例醒来读走并执行。⛔ 只有 30 秒内的命令才会被执行。</para>
/// </summary>
public static class CommandChannel
{
    /// <summary>命令行开关前缀。</summary>
    public const string Switch = "--csh-cmd";

    /// <summary>第二个实例留给第一个实例的"信箱"。</summary>
    private static string CommandFile => Path.Combine(AppPaths.DataDir, "pending-command.txt");

    /// <summary>超过这个时长的待处理命令直接丢弃。</summary>
    private static readonly TimeSpan QueueMaxAge = TimeSpan.FromSeconds(30);

    /// <summary>从命令行里取出命令（取不到返回 null）。</summary>
    public static string? ExtractFromCommandLine()
    {
        try
        {
            var argv = Environment.GetCommandLineArgs();
            for (var i = 0; i < argv.Length - 1; i++)
            {
                if (!argv[i].Equals(Switch, StringComparison.OrdinalIgnoreCase)) continue;
                var cmd = (argv[i + 1] ?? "").Trim();
                if (cmd.Length > 0) return cmd;
            }
        }
        catch
        {
            // 命令行读不到就当没给
        }
        return null;
    }

    /// <summary>把命令留给已经在跑的实例。</summary>
    public static bool Queue(string command)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);

            var text = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)
                       + Environment.NewLine + command;

            var tmp = CommandFile + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            File.Move(tmp, CommandFile, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("cmd", "传递命令失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>取走待处理的命令（取到就删文件）。没有、已过期、内容坏了都返回 null。</summary>
    public static string? TryTakeQueued()
    {
        try
        {
            if (!File.Exists(CommandFile)) return null;

            string text;
            try { text = File.ReadAllText(CommandFile, Encoding.UTF8); }
            catch (IOException) { return null; }

            File.Delete(CommandFile);

            var lines = text.Replace("\r\n", "\n").Split('\n');
            if (lines.Length < 2) return null;

            if (!long.TryParse(lines[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stamp))
                return null;

            var age = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(stamp);
            if (age < TimeSpan.Zero || age > QueueMaxAge) return null;

            var cmd = string.Join("\n", lines, 1, lines.Length - 1).Trim();
            return cmd.Length > 0 ? cmd : null;
        }
        catch (Exception ex)
        {
            AppLog.Warn("cmd", "读取待处理命令失败：" + ex.Message);
            return null;
        }
    }

    /// <summary>执行一条命令。返回是否认识这条命令。</summary>
    public static bool Execute(string command)
    {
        var parts = command.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        var verb = parts[0].Trim().ToLowerInvariant();

        try
        {
            switch (verb)
            {
                case "ping":
                    AppLog.Info("cmd", "收到 ping");
                    return true;

                case "sidebar-expand":
                    Views.ToolSidebarWindow.ExpandForAutomation();
                    return true;

                case "sidebar-collapse":
                    Views.ToolSidebarWindow.CollapseForAutomation();
                    return true;

                case "sidebar-toggle":
                    Views.ToolSidebarWindow.ToggleForAutomation();
                    return true;

                case "sidebar-show":
                    Views.ToolSidebarWindow.ShowSidebar();
                    return true;

                case "sidebar-hide":
                    Views.ToolSidebarWindow.HideSidebar();
                    return true;

                case "sidebar-modules":
                    Views.ToolSidebarWindow.ApplyModules();
                    AppLog.Info("cmd", "已重建侧边栏模块");
                    return true;

                default:
                    AppLog.Warn("cmd", "不认识的命令：" + verb);
                    return false;
            }
        }
        catch (Exception ex)
        {
            AppLog.Exception("cmd", ex, "执行命令 " + verb);
            return false;
        }
    }
}
