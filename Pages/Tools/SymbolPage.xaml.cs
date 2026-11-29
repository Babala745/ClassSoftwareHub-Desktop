using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ClassSoftwareHub.Desktop.Pages.Tools;

/// <summary>
/// 特殊字符速查（P1-19，2026-11-29）。按分类浏览数学符号 / 希腊字母 / 重音 / 箭头 / 常用标记，
/// 单击任意字符即复制到剪贴板。
///
/// ⚠️ 分类与按钮在代码里手建：XAML 里放 ItemsControl + x:Bind 在本工程有 WMC9999 前科
///    （见 AppDataPage 文件头），手建最稳。搜索框按名称或符号即时过滤。
/// </summary>
public sealed partial class SymbolPage : Page
{
    private sealed record SymbolItem(string Char, string Name);
    private sealed record SymbolGroup(string Title, IReadOnlyList<SymbolItem> Items);

    // 字符集：名称用于搜索，符号本体用于显示与复制。
    private static readonly SymbolGroup[] Groups =
    {
        new("数学符号", new[]
        {
            new SymbolItem("≈", "约等于"), new SymbolItem("≠", "不等于"), new SymbolItem("≤", "小于等于"),
            new SymbolItem("≥", "大于等于"), new SymbolItem("±", "正负号"), new SymbolItem("×", "乘号"),
            new SymbolItem("÷", "除号"), new SymbolItem("∞", "无穷"), new SymbolItem("∑", "求和"),
            new SymbolItem("∏", "连乘"), new SymbolItem("√", "根号"), new SymbolItem("∫", "积分"),
            new SymbolItem("∂", "偏导"), new SymbolItem("∈", "属于"), new SymbolItem("∉", "不属于"),
            new SymbolItem("⊂", "子集"), new SymbolItem("⊃", "超集"), new SymbolItem("∪", "并集"),
            new SymbolItem("∩", "交集"), new SymbolItem("∅", "空集"), new SymbolItem("θ", "西塔"),
            new SymbolItem("∴", "所以"), new SymbolItem("∵", "因为"), new SymbolItem("∝", "正比于"),
        }),
        new("希腊字母", new[]
        {
            new SymbolItem("α", "alpha"), new SymbolItem("β", "beta"), new SymbolItem("γ", "gamma"),
            new SymbolItem("δ", "delta"), new SymbolItem("ε", "epsilon"), new SymbolItem("ζ", "zeta"),
            new SymbolItem("η", "eta"), new SymbolItem("θ", "theta"), new SymbolItem("ι", "iota"),
            new SymbolItem("κ", "kappa"), new SymbolItem("λ", "lambda"), new SymbolItem("μ", "mu"),
            new SymbolItem("ν", "nu"), new SymbolItem("ξ", "xi"), new SymbolItem("π", "pi"),
            new SymbolItem("ρ", "rho"), new SymbolItem("σ", "sigma"), new SymbolItem("τ", "tau"),
            new SymbolItem("φ", "phi"), new SymbolItem("χ", "chi"), new SymbolItem("ψ", "psi"),
            new SymbolItem("ω", "omega"), new SymbolItem("Δ", "大写 Delta"), new SymbolItem("Ω", "大写 Omega"),
        }),
        new("重音与拉丁", new[]
        {
            new SymbolItem("ā", "a 长音"), new SymbolItem("á", "a 锐音"), new SymbolItem("à", "a 钝音"),
            new SymbolItem("â", "a 扬音"), new SymbolItem("ä", "a 分音"), new SymbolItem("å", "a 上圈"),
            new SymbolItem("ç", "c 软音符"), new SymbolItem("é", "e 锐音"), new SymbolItem("è", "e 钝音"),
            new SymbolItem("ê", "e 扬音"), new SymbolItem("ë", "e 分音"), new SymbolItem("í", "i 锐音"),
            new SymbolItem("ñ", "n 波浪号"), new SymbolItem("ó", "o 锐音"), new SymbolItem("ö", "o 分音"),
            new SymbolItem("ú", "u 锐音"), new SymbolItem("ü", "u 分音"), new SymbolItem("ß", "德语 eszett"),
            new SymbolItem("æ", "ae 连字"), new SymbolItem("œ", "oe 连字"), new SymbolItem("°", "度"),
        }),
        new("箭头", new[]
        {
            new SymbolItem("←", "左箭头"), new SymbolItem("→", "右箭头"), new SymbolItem("↑", "上箭头"),
            new SymbolItem("↓", "下箭头"), new SymbolItem("↔", "左右箭头"), new SymbolItem("↕", "上下箭头"),
            new SymbolItem("⇒", "右双箭头"), new SymbolItem("⇔", "双向双箭头"), new SymbolItem("↗", "右上箭头"),
            new SymbolItem("↘", "右下箭头"), new SymbolItem("⟶", "长右箭头"), new SymbolItem("⤴", "转右上"),
        }),
        new("常用标记", new[]
        {
            new SymbolItem("✓", "对勾"), new SymbolItem("✗", "叉号"), new SymbolItem("★", "实心星"),
            new SymbolItem("☆", "空心星"), new SymbolItem("●", "实心圆"), new SymbolItem("○", "空心圆"),
            new SymbolItem("◆", "实心菱形"), new SymbolItem("◇", "空心菱形"), new SymbolItem("§", "章节号"),
            new SymbolItem("¶", "段落号"), new SymbolItem("†", "剑号"), new SymbolItem("‡", "双剑号"),
            new SymbolItem("©", "版权"), new SymbolItem("®", "注册"), new SymbolItem("™", "商标"),
            new SymbolItem("€", "欧元"), new SymbolItem("£", "英镑"), new SymbolItem("¥", "人民币"),
        }),
    };

    public SymbolPage()
    {
        InitializeComponent();
        BuildCategories("");
    }

    /// <summary>按搜索词重建分类面板。空词显示全部；匹配名称或符号本体。</summary>
    private void BuildCategories(string query)
    {
        CategoryPanel.Children.Clear();

        var q = query.Trim();
        foreach (var group in Groups)
        {
            var matched = q.Length == 0
                ? group.Items
                : group.Items.Where(s =>
                    s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(s.Char, q, StringComparison.Ordinal)).ToList();

            if (matched.Count == 0) continue;
            CategoryPanel.Children.Add(BuildGroup(group.Title, matched));
        }

        if (CategoryPanel.Children.Count == 0)
        {
            CategoryPanel.Children.Add(new TextBlock
            {
                Text = "没有匹配的字符。", FontSize = 13, Opacity = 0.6,
            });
        }
    }

    private UIElement BuildGroup(string title, IReadOnlyList<SymbolItem> items)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = title, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });

        // 用 WrapPanel 自动换行：CommunityToolkit 的 WrapPanel 需要额外命名空间，
        // 这里用 ItemsWrapGrid 的替代 —— 直接手建 UniformGrid 风格的行不行，
        // 最稳妥是用 StackPanel 横向分行，每行固定若干枚。
        const int perRow = 10;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var col = 0;
        foreach (var item in items)
        {
            if (col == perRow)
            {
                panel.Children.Add(row);
                row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                col = 0;
            }
            row.Children.Add(BuildSymbolButton(item));
            col++;
        }
        if (col > 0) panel.Children.Add(row);

        return panel;
    }

    private Button BuildSymbolButton(SymbolItem item)
    {
        var btn = new Button
        {
            Width = 44, Height = 44,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Tag = item.Char,
            Content = new TextBlock
            {
                Text = item.Char, FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        ToolTipService.SetToolTip(btn, item.Name);
        AutomationProperties.SetName(btn, item.Name);
        btn.Click += Symbol_Click;
        return btn;
    }

    private void Symbol_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string ch) return;
        if (Core.ClipboardHelper.CopyText(ch))
        {
            CopyNotice.Message = $"已复制「{ch}」（{AutomationProperties.GetName(btn)}）到剪贴板。";
            CopyNotice.IsOpen = false;   // 先关再开，连续点击也能刷新提示
            CopyNotice.IsOpen = true;
        }
        else
        {
            CopyNotice.Severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            CopyNotice.Message = "写入剪贴板失败，详情见日志。";
            CopyNotice.IsOpen = false;
            CopyNotice.IsOpen = true;
            CopyNotice.Severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        => BuildCategories(SearchBox.Text ?? "");
}
