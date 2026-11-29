using System;
using System.Diagnostics;
using Microsoft.UI.Dispatching;

namespace ClassSoftwareHub.Desktop.Services;

/// <summary>
/// 课堂计时器的**全局**倒计时状态与到点提醒。
///
/// <para>
/// 为什么要有这一层（2026-11-27 修）：倒计时页是 <c>NavigationCacheMode="Disabled"</c>，
/// 用户切到别的页面时页面就被销毁了。原来响铃只由页面自己的 <c>Tick</c> 触发，
/// 而 <c>Unloaded</c> 里又 <c>_timer.Stop()</c> —— 于是：
/// 切页 → 计时停 → 再也没有 Tick → <b>倒计时到点不响</b>；回到页面时状态也全丢了。
/// 老师开学时最常干的正是「开个十分钟倒计时，然后切去放 PPT」。
/// </para>
///
/// <para>
/// 口径：只管<b>倒计时</b>。秒表是本页的即时工具，切走就归零，不需要跨页存活。
/// 时间基准用 <see cref="Stopwatch"/>（单调递增），不受系统时间被改、休眠唤醒的影响。
/// </para>
///
/// <para>
/// ⛔ 这个类不持有任何页面引用；页面在 <c>Loaded</c> 订阅、<c>Unloaded</c> 退订，
/// 否则页面会被事件钉在内存里。
/// </para>
///
/// <para>
/// 2026-11-29：两个事件（<c>Tick</c> / <c>Reached</c>）改成**自定义 add/remove 访问器**，
/// 好处是能数着订阅者：<b>第一个订阅者进来才把 100ms 的泵转起来，最后一个走掉就停</b>
/// （没人在看的时候不必空转）。公开用法一点没变，调用点照旧 <c>+= / -=</c>。
/// </para>
/// </summary>
public static class ClassroomTimer
{
    private static readonly object Gate = new();

    private static DispatcherQueueTimer? _pump;
    private static readonly Stopwatch Clock = new();

    private static long _totalMs;
    private static long _remainAtResume;     // 上次「开始/继续」那一刻的剩余毫秒
    private static bool _running;
    private static bool _finished;

    // ── 事件与订阅计数（2026-11-29）──────────────────────────────────────
    //
    // ⚠️ 为什么不用 `public static event Action? Tick;` 那种字段式事件：
    //    字段式事件**没法知道有没有人在订**，于是 100ms 的泵只能一直转 ——
    //    页面早就走了（甚至从没打开过），泵还在后台空转。
    //    改成自定义 add/remove 就能数着订阅者：
    //      · 第一个订阅者进来 → 把泵建起来并转起来；
    //      · 最后一个订阅者走掉 → 把泵停下来（没事干就别转）。
    //
    // ⚠️ **公开用法一点没变**：调用点照旧写 `ClassroomTimer.Tick += 句柄;` / `-= 句柄;`。

    /// <summary>Tick 的实际订阅者（字段式事件换成自定义访问器后，得自己存）。</summary>
    private static Action? _tickHandlers;

    /// <summary>Reached 的实际订阅者。</summary>
    private static Action? _reachedHandlers;

    /// <summary>
    /// 订阅者人数。**直接从委托本身数**，不另维护计数器 ——
    /// 另记一个 int 迟早会跟委托列表对不上（同一个句柄 += 两次、-= 一次那种），
    /// 一旦数错就会"以为还有人订"（泵停不掉）或"以为没人订"（提前停）。
    /// </summary>
    private static int TickSubscriberCount => _tickHandlers?.GetInvocationList().Length ?? 0;
    private static int ReachedSubscriberCount => _reachedHandlers?.GetInvocationList().Length ?? 0;

    /// <summary>每 100ms 一次（仅用于页面刷新大数字与进度条）。</summary>
    public static event Action? Tick
    {
        add
        {
            lock (Gate)
            {
                _tickHandlers += value;

                // 第一个订阅者 → 把泵转起来（后面的人只是搭车）
                if (TickSubscriberCount == 1) StartPump();
            }
        }
        remove
        {
            lock (Gate)
            {
                _tickHandlers -= value;

                // 最后一个订阅者走掉 → 没人看就别转了
                if (TickSubscriberCount == 0 && ReachedSubscriberCount == 0) StopPumpIfIdle();
            }
        }
    }

    /// <summary>到点瞬间（页面若还在，用它开始闪烁；不在时只响铃）。</summary>
    public static event Action? Reached
    {
        add
        {
            lock (Gate)
            {
                _reachedHandlers += value;
                if (ReachedSubscriberCount == 1) StartPump();
            }
        }
        remove
        {
            lock (Gate)
            {
                _reachedHandlers -= value;
                if (TickSubscriberCount == 0 && ReachedSubscriberCount == 0) StopPumpIfIdle();
            }
        }
    }

    /// <summary>倒计时是否在跑。</summary>
    public static bool Running
    {
        get { lock (Gate) return _running; }
    }

    /// <summary>是否已经走到 0（等用户「重新开始」）。</summary>
    public static bool Finished
    {
        get { lock (Gate) return _finished; }
    }

    /// <summary>当前设定的总时长（毫秒）。</summary>
    public static long TotalMs
    {
        get { lock (Gate) return _totalMs; }
    }

    /// <summary>剩余毫秒（跑着的时候按单调时钟实时算）。</summary>
    public static long RemainingMs()
    {
        lock (Gate)
        {
            if (!_running) return _remainAtResume;

            var left = _remainAtResume - Clock.ElapsedMilliseconds;
            return left > 0 ? left : 0;
        }
    }

    /// <summary>
    /// 设定时长（未运行时才生效）。页面改输入框时调它，回到页面也能看到上次定的时长。
    /// </summary>
    public static void Configure(long totalMs)
    {
        lock (Gate)
        {
            if (_running) return;

            _totalMs = Math.Max(0, totalMs);
            _remainAtResume = _totalMs;
            _finished = false;
        }
    }

    /// <summary>
    /// 开始（或从剩余时间继续）。<paramref name="totalMs"/> 是进度条用的总时长，
    /// <paramref name="remainMs"/> 是这一次要跑多久。
    /// </summary>
    public static void Start(long totalMs, long remainMs)
    {
        lock (Gate)
        {
            _totalMs = Math.Max(1, totalMs);
            _remainAtResume = Math.Clamp(remainMs, 1, _totalMs);
            _finished = false;
            _running = true;
            Clock.Restart();
        }

        // ⚠️ 就算**一个订阅者都没有**也得转 —— 倒计时到点要响铃，
        //    而老师很可能早就切到别的页面去了（页面一退订就没人了）。
        StartPump();
    }

    /// <summary>暂停：把剩余时间定格下来。</summary>
    public static void Pause()
    {
        lock (Gate)
        {
            if (!_running) return;

            _remainAtResume = Math.Max(0, _remainAtResume - Clock.ElapsedMilliseconds);
            _running = false;
            Clock.Reset();
        }
    }

    /// <summary>回到初始状态（剩余 = 总时长）。</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            _running = false;
            _finished = false;
            _remainAtResume = _totalMs;
            Clock.Reset();
        }

        _pump?.Stop();
    }

    /// <summary>换模式时清干净（页面切到秒表）。</summary>
    public static void Stop()
    {
        lock (Gate)
        {
            _running = false;
            _finished = false;
            _remainAtResume = _totalMs;
            Clock.Reset();
        }

        _pump?.Stop();
    }

    /// <summary>把 100ms 的泵建起来并转起来。</summary>
    private static void StartPump()
    {
        EnsurePump();
        _pump?.Start();
    }

    /// <summary>
    /// 没人订、也没在倒计时 ⇒ 没必要转了，停掉。
    ///
    /// ⚠️ **倒计时还在跑的时候不能停** —— 泵是"到点响铃"的执行者，
    ///    页面退订后（切去放 PPT）就没人订了，这时候停泵 = 铃永远不响，
    ///    正是 2026-11-27 那次要修的老毛病（见类注释）。
    /// </summary>
    /// <remarks>调用方已经持有 <see cref="Gate"/>（本方法自己也再取一次，Monitor 可重入）。</remarks>
    private static void StopPumpIfIdle()
    {
        lock (Gate)
        {
            if (TickSubscriberCount > 0 || ReachedSubscriberCount > 0) return;
            if (_running) return;      // ⛔ 还在倒计时 → 泵必须留着响铃
        }

        _pump?.Stop();
    }

    private static void EnsurePump()
    {
        if (_pump is not null) return;

        var queue = App.MainWindow?.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        if (queue is null) return;      // 没有 UI 线程（理论上不会）就只当个状态容器

        _pump = queue.CreateTimer();
        _pump.Interval = TimeSpan.FromMilliseconds(100);
        _pump.IsRepeating = true;
        _pump.Tick += (_, _) => OnTick();
    }

    private static void OnTick()
    {
        var hitZero = false;

        lock (Gate)
        {
            if (!_running)
            {
                _pump?.Stop();
                return;
            }

            if (_remainAtResume - Clock.ElapsedMilliseconds <= 0)
            {
                _remainAtResume = 0;
                _running = false;
                _finished = true;
                Clock.Reset();
                hitZero = true;
            }
        }

        if (hitZero)
        {
            _pump?.Stop();

            // 铃在这一层响：页面不在也要响（这正是这条改动要解决的问题）
            try { TimerAlarm.Play(); }
            catch (Exception ex) { Core.AppLog.Info("timer", "到点响铃失败：" + ex.Message); }

            try { _reachedHandlers?.Invoke(); }
            catch (Exception ex) { Core.AppLog.Info("timer", "到点回调失败：" + ex.Message); }

            return;
        }

        try { _tickHandlers?.Invoke(); }
        catch (Exception ex) { Core.AppLog.Info("timer", "刷新计时失败：" + ex.Message); }
    }
}
