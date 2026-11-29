using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace ClassSoftwareHub.Desktop.Core;

/// <summary>
/// 剪贴板唯一入口（2026-11-29 统一）。
///
/// <para>
/// 为什么收口：全项目有二十多处各写各的"复制到剪贴板"，多数没做失败处理 ——
/// 剪贴板被别的进程占着时 WinRT 会抛 <c>COMException</c>
/// （0x800401D0「另一个应用正在使用剪贴板」），有的地方直接崩，有的地方静默失败，
/// 用户看到的行为完全对不上。
/// </para>
///
/// <para>
/// 这里的规矩：
/// <list type="bullet">
///   <item><b>只在 UI 线程调用</b> —— WinRT 的剪贴板 API 要求调用线程有消息泵；
///       线程不对同样抛 COMException，这里一并兜住。</item>
///   <item>失败<b>不抛</b>：只记日志（<see cref="AppLog"/>），把"成功与否"交给调用方，
///       由调用方决定给不给用户一句提示（有的地方要弹 Toast，有的地方按钮就变个字）。</item>
/// </list>
/// </para>
///
/// <para>
/// ⚠️ 只管**文本**。图片走的是 <c>DataPackage.SetBitmap</c>（见 <c>Services\ScreenCapture</c>），
/// 格式不一样，别往这里塞。
/// </para>
/// </summary>
internal static class ClipboardHelper
{
    /// <summary>把文本复制到剪贴板。失败不抛，返回是否成功（调用方可给用户一句提示）。</summary>
    public static bool CopyText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;

        DataPackage package;
        try
        {
            package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(text);
        }
        catch (Exception ex)
        {
            AppLog.Exception("clipboard", ex, "准备剪贴板内容失败");
            return false;
        }

        return Copy(package);
    }

    /// <summary>
    /// 把一个已经装配好的数据包（图片等非文本内容）写进剪贴板。失败不抛，返回是否成功。
    /// </summary>
    public static bool Copy(DataPackage package)
    {
        try
        {
            Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            // 剪贴板被别的进程占着是常事（历史上真踩过）—— 记日志，不砸到用户脸上。
            AppLog.Exception("clipboard", ex, "写入剪贴板失败");
            return false;
        }

        // Flush 单独包：写进去 ≠ 程序退出后还在。没有它，退出即丢（好几个调用点都踩过这个坑）。
        try { Clipboard.Flush(); }
        catch (Exception ex) { AppLog.Warn("clipboard", "剪贴板 Flush 失败（退出后内容可能丢失）：" + ex.Message); }

        return true;
    }

    /// <summary>
    /// 读剪贴板文本；读不到返回 null。
    ///
    /// <para>⚠️ 这是**同步**读：内容已经在剪贴板里时立刻拿得到；
    /// 内容由别的进程现提供时要等 WinRT 的异步回调，而回调要回到**调用线程**的消息泵 ——
    /// 在 UI 线程上阻塞等会把自己锁死。这种场景请用 <see cref="GetTextAsync"/>。</para>
    /// </summary>
    public static string? GetText()
    {
        try
        {
            var view = Clipboard.GetContent();
            if (view is null || !view.Contains(StandardDataFormats.Text)) return null;

            var op = view.GetTextAsync();

            // 内容已经在剪贴板里了 → 直接取，不用等（绝大多数情况）
            if (op.Status == AsyncStatus.Completed) return Clean(op.GetResults());

            // 还在路上：最多等 1 秒，等不到就算读不到。
            // ⛔ 用 AsTask() 而不是 op.Completed 回调：那玩意在"操作已完成之后再赋值"时行为不可靠。
            var task = op.AsTask();
            return task.Wait(TimeSpan.FromSeconds(1)) ? Clean(task.Result) : null;
        }
        catch (Exception ex)
        {
            AppLog.Exception("clipboard", ex, "读取剪贴板文本");
            return null;
        }
    }

    /// <summary>
    /// 异步读剪贴板文本（推荐用于 UI 线程上的"粘贴"这类操作）。
    /// 跨进程取内容时 WinRT 要走异步回调，同步等会锁死 UI 线程，所以单独给一条异步的路。
    /// </summary>
    public static async Task<string?> GetTextAsync()
    {
        try
        {
            var view = Clipboard.GetContent();
            if (view is null || !view.Contains(StandardDataFormats.Text)) return null;

            var text = await view.GetTextAsync();
            return Clean(text);
        }
        catch (Exception ex)
        {
            AppLog.Exception("clipboard", ex, "读取剪贴板文本");
            return null;
        }
    }

    /// <summary>空串当"没有内容"（调用方不用再判一次）。</summary>
    private static string? Clean(string? text) => string.IsNullOrEmpty(text) ? null : text;
}
