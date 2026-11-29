using System;
using System.Collections.Generic;
using ClassSoftwareHub.Desktop.Views.Markdown;
using ClassSoftwareHub.Desktop.Views.Share;

namespace ClassSoftwareHub.Desktop.Views;

/// <summary>
/// 侧边栏「独立窗口」模块的窗口类型注册表。
///
/// <para><b>为什么需要它</b>：<c>Data/SidebarModule</c> 属于数据层，原先在模块清单里直接写
/// <c>typeof(Views.XXXWindow)</c>，造成 Data → Views 反向依赖（数据层被 UI 框架绑死，无法独立测试）。
/// 现在数据层只存一个字符串 <c>WindowKey</c>，由本注册表在 Views 侧把 key 反查成窗口类型。</para>
///
/// <para>注册放在静态构造函数里，第一次访问即完成，无需在启动流程里手动调用——避免
/// <c>--window=id</c> 在 MainWindow 构造早期取不到映射的时序问题。</para>
/// </summary>
public static class SidebarWindowRegistry
{
    private static readonly Dictionary<string, Type> ByKey = new(StringComparer.Ordinal)
    {
        ["image-color"] = typeof(ImageColorWindow),
        ["dictionary"] = typeof(QuickLookupWindow),
        ["encoding"] = typeof(HashCheckWindow),
        ["file-search"] = typeof(FileSearchWindow),
        ["free-view"] = typeof(FreeViewWindow),
        ["tool-markdown"] = typeof(MarkdownWindow),
        ["tool-qrcode"] = typeof(QrShareWindow),
    };

    /// <summary>按 key 解析窗口类型；未注册返回 false（调用方回退到学科工具窗 / 记警告）。</summary>
    public static bool TryResolve(string? key, out Type type)
    {
        if (key is not null && ByKey.TryGetValue(key, out var found))
        {
            type = found;
            return true;
        }
        type = null!;
        return false;
    }
}
