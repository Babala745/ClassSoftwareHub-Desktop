using System;
using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClassSoftwareHub.Desktop.Pages.Tools;

/// <summary>
/// 间隔计时器（P0-16，2026-11-29）：工作段 / 休息段循环，段间响铃并自动切换。
/// 自带 DispatcherQueueTimer + Stopwatch，不依赖 Services.ClassroomTimer（那个是全局倒计时页的）。
/// 离开页面就停表（本页的循环不需要后台继续）。
/// </summary>
public sealed partial class IntervalTimerToolPage : Page
{
    private enum Phase { Idle, Work, Rest }

    private readonly DispatcherQueueTimer _timer;
    private readonly Stopwatch _watch = new();

    private Phase _phase = Phase.Idle;
    private long _segmentMs;       // 当前段总时长
    private long _remainMs;        // 当前段剩余
    private int _completedRounds;  // 已完成的工作段数
    private bool _paused;

    public IntervalTimerToolPage()
    {
        InitializeComponent();
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => OnTick();
        Unloaded += (_, _) => HardStop();
        RefreshDisplay();
    }

    private int WorkMinutes => Clamp(WorkBox.Value, 1, 180);
    private int RestMinutes => Clamp(RestBox.Value, 1, 180);
    private int MaxRounds => Clamp(RoundsBox.Value, 0, 999);

    private static int Clamp(double v, int min, int max)
    {
        if (double.IsNaN(v)) return min;
        return (int)Math.Max(min, Math.Min(max, Math.Round(v)));
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_phase == Phase.Idle)
        {
            _completedRounds = 0;
            BeginSegment(Phase.Work);
            StatusText.Text = "计时进行中。修改时长会在下一段生效。";
        }
        else if (_paused)
        {
            _paused = false;
            _watch.Restart();
            _timer.Start();
            StatusText.Text = "已继续。";
        }
        SyncButtons();
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (_phase == Phase.Idle) return;
        _remainMs = Math.Max(0, _segmentMs - _watch.ElapsedMilliseconds);
        _paused = true;
        _timer.Stop();
        StatusText.Text = "已暂停。";
        SyncButtons();
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        HardStop();
        StatusText.Text = "已停止。";
    }

    private void HardStop()
    {
        _timer.Stop();
        _watch.Stop();
        _phase = Phase.Idle;
        _paused = false;
        _remainMs = 0;
        Services.TimerAlarm.Stop();
        RefreshDisplay();
        SyncButtons();
    }

    private void BeginSegment(Phase phase)
    {
        _phase = phase;
        _segmentMs = (phase == Phase.Work ? WorkMinutes : RestMinutes) * 60_000L;
        _remainMs = _segmentMs;
        _paused = false;
        _watch.Restart();
        _timer.Start();
        RefreshDisplay();
        SyncButtons();
    }

    private void OnTick()
    {
        if (_phase == Phase.Idle || _paused) return;

        _remainMs = _segmentMs - _watch.ElapsedMilliseconds;
        if (_remainMs > 0)
        {
            RefreshDisplay();
            return;
        }

        // 本段到点
        Services.TimerAlarm.Play();

        if (_phase == Phase.Work)
        {
            _completedRounds++;
            var max = MaxRounds;
            if (max > 0 && _completedRounds >= max)
            {
                HardStop();
                PhaseText.Text = "全部完成";
                DisplayText.Text = "完成";
                RoundText.Text = $"共完成 {_completedRounds} 轮";
                StatusText.Text = "所有轮次已完成。";
                return;
            }
            BeginSegment(Phase.Rest);
        }
        else
        {
            BeginSegment(Phase.Work);
        }
    }

    private void RefreshDisplay()
    {
        switch (_phase)
        {
            case Phase.Idle:
                PhaseText.Text = "准备就绪";
                DisplayText.Text = $"{WorkMinutes:00}:00";
                RoundText.Text = "";
                break;
            case Phase.Work:
                PhaseText.Text = "工作中";
                DisplayText.Text = FormatTime(_remainMs);
                RoundText.Text = RoundLabel();
                break;
            case Phase.Rest:
                PhaseText.Text = "休息中";
                DisplayText.Text = FormatTime(_remainMs);
                RoundText.Text = RoundLabel();
                break;
        }
    }

    private string RoundLabel()
    {
        var max = MaxRounds;
        return max > 0
            ? $"第 {_completedRounds + 1} / {max} 轮"
            : $"第 {_completedRounds + 1} 轮（无限）";
    }

    private void SyncButtons()
    {
        StartButton.IsEnabled = _phase == Phase.Idle || _paused;
        StartButton.Content = _paused ? "继续" : "开始";
        PauseButton.IsEnabled = _phase != Phase.Idle && !_paused;
        StopButton.IsEnabled = _phase != Phase.Idle;
    }

    private static string FormatTime(long ms)
    {
        var total = (int)Math.Ceiling(ms / 1000.0);
        return $"{total / 60:00}:{total % 60:00}";
    }
}
