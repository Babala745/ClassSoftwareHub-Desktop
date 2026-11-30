using System.Collections.Generic;

namespace ClassSoftwareHub.Desktop.Core;

/// <summary>
/// Markdown 表格通用解析（P2 第 13 项，2026-11-30）。
///
/// <para>把 <c>MarkdownExport</c> / <c>MarkdownText</c> / <c>MarkdownView</c> 三份
/// <b>逐字等价</b>的辅助方法收口到这里。只收 <see cref="SplitRow"/> 与 <see cref="IndentOf"/>：
/// 这两个三份逻辑完全一致（仅局部变量名不同），抽取是零行为改变的。</para>
///
/// <para>⚠️ 其余几个（<c>IsTableDivider</c> / <c>TrimTaskBox</c> / <c>TryOrderedItem</c>）
/// <b>没有</b>收进来 —— 它们三份之间已有语义差异（如 Export 的 IsTableDivider 不 Trim、
/// Export 的 TrimTaskBox 带方框字符而 Text 的不带），合并会改变渲染行为，且没有渲染快照测试兜底。
/// 保持各自原地，等补了三份解析的快照测试再统一。</para>
/// </summary>
public static class MarkdownTable
{
    /// <summary>
    /// 拆一行表格为单元格：全角｜归一化为 |、去掉首尾 |、每个单元格去首尾空白。
    /// </summary>
    public static List<string> SplitRow(string line)
    {
        var text = line.Trim().Replace('｜', '|');
        if (text.StartsWith('|')) text = text[1..];
        if (text.EndsWith('|')) text = text[..^1];

        var cells = new List<string>();
        foreach (var part in text.Split('|')) cells.Add(part.Trim());
        return cells;
    }

    /// <summary>行首缩进宽度：空格记 1、Tab 记 4，遇到第一个非空白即停。</summary>
    public static int IndentOf(string raw)
    {
        var count = 0;
        foreach (var ch in raw)
        {
            if (ch == ' ') count++;
            else if (ch == '\t') count += 4;
            else break;
        }
        return count;
    }
}
