using System;

namespace ClassSoftwareHub.Desktop.Services;

/// <summary>
/// 设置生效的统一出口：改完设置后把副作用应用到运行时。
///
/// <para>⛔ 为什么要它：设置页里改「主题」会调 <c>MainWindow.SetTheme</c>，改「快捷键」会调
/// <c>RefreshHotkeys</c>，改「边条位置」会调 <c>ToolSidebarWindow.ApplySetting</c>；
/// 而 API 的 <c>set-setting</c> 直接反射改属性就完事 —— 结果是
/// 「命令返回成功，但界面纹丝不动，要重启才生效」。</para>
///
/// <para>用法：先记下改之前的值，改完再调 <see cref="ApplyChanged"/>。</para>
/// </summary>
public static class SettingsApplier
{
    /// <summary>
    /// 对比改前/改后的设置，把该生效的副作用打上去。
    /// </summary>
    /// <param name="before">改之前的设置快照（可为 null，表示"不知道之前是什么"）。</param>
    /// <param name="after">改之后的设置。</param>
    public static void ApplyChanged(AppSettings? before, AppSettings after)
    {
        try
        {
            // ⛔ 之前是 null（API 直接改的）→ 不知道改了哪些，
            //    那就把"可能需要刷新"的几项全刷一遍（宁可多刷，不要不刷）。
            if (before is null)
            {
                App.MainWindow?.SetTheme(after.Theme);
                App.MainWindow?.RefreshHotkeys();
                Views.ToolSidebarWindow.ApplySetting();
                Views.ToolSidebarWindow.ApplyHeightRatio();
                return;
            }

            if (!string.Equals(before.Theme, after.Theme, StringComparison.OrdinalIgnoreCase))
                App.MainWindow?.SetTheme(after.Theme);

            if (before.HotkeysEnabled != after.HotkeysEnabled
                || before.HotkeyShow != after.HotkeyShow
                || before.HotkeyAnnounce != after.HotkeyAnnounce
                || before.HotkeyTimer != after.HotkeyTimer
                || before.HotkeyPptTouch != after.HotkeyPptTouch
                || before.HotkeyFileSearch != after.HotkeyFileSearch)
            {
                App.MainWindow?.RefreshHotkeys();
            }

            // 边条：位置/贴边/列数/密度/模块清单任一变了都要重排并重新量尺寸
            if (before.SidebarEdge != after.SidebarEdge
                || before.SidebarMode != after.SidebarMode
                || before.SidebarFreeEdge != after.SidebarFreeEdge
                || before.SidebarColumns != after.SidebarColumns
                || before.SidebarDensity != after.SidebarDensity
                || before.SidebarExpandedDensity != after.SidebarExpandedDensity
                || before.SidebarHeightRatio != after.SidebarHeightRatio
                || before.SidebarHeightAuto != after.SidebarHeightAuto
                || before.SidebarCollapsedGap != after.SidebarCollapsedGap
                || before.SidebarEnabled != after.SidebarEnabled)
            {
                Views.ToolSidebarWindow.ApplySetting();
            }

            if (before.SidebarFooterEnabled != after.SidebarFooterEnabled)
                Views.ToolSidebarWindow.ApplyFooterSetting();
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("settings", ex, "应用设置副作用");
        }
    }
}
