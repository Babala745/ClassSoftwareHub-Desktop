using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;

namespace ClassSoftwareHub.Desktop.Core;

/// <summary>
/// 对话框的**统一入口**：保证同一时刻只弹一个。
///
/// <para>为什么需要它：WinUI 3 的 <c>ContentDialog.ShowAsync()</c> 在**已经有对话框打开**时
/// 会抛 <c>InvalidOperationException</c>（"ContentDialog can only have one open at a time"）。
/// 本项目有五十多处弹窗，页面切换、后台任务回调、托盘操作都可能撞上 ——
/// 撞上了的后果是"用户点了没反应"（Release 下被全局异常处理器吃掉，界面毫无变化），
/// 或者干脆崩（Debug 下异常照常抛出）。</para>
///
/// <para>做法：用一个信号量把弹窗**排队** —— 后来的等前面的关掉再弹。
/// ⛔ 别在弹窗打开期间再弹第二个（自己等自己 = 死锁）；真要嵌套，先把外层关掉。</para>
///
/// <para>⚠️ 调用方必须在 **UI 线程**上调用（WinUI 的老规矩）：
/// <c>await</c> 会回到调用方的同步上下文，UI 事件处理器里调用没问题，
/// 后台线程里调用要把对话框切回 UI 线程再 <c>await</c>。</para>
/// </summary>
public static class DialogRunner
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>排队显示一个对话框，返回用户的选择。</summary>
    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (dialog is null) return ContentDialogResult.None;

        await Gate.WaitAsync();
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            Gate.Release();
        }
    }
}
