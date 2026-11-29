using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ClassSoftwareHub.Desktop.Controls;

/// <summary>视觉树查找统一入口（原先在 5 个页面各写一份 DFS）。</summary>
public static class VisualTreeExtensions
{
    /// <summary>深度优先找第一个匹配类型的后裔元素；找不到返回 null。</summary>
    public static T? FindDescendant<T>(this DependencyObject node) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T hit) return hit;
            if (child.FindDescendant<T>() is { } deep) return deep;
        }
        return null;
    }
}
