using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using ClassSoftwareHub.Desktop.Core;
using ClassSoftwareHub.Desktop.Data;
using ClassSoftwareHub.Desktop.Services;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Text;
using Windows.Graphics;
using Windows.Storage;
using WinRT.Interop;

namespace ClassSoftwareHub.Desktop.Views;

public sealed partial class ToolSidebarWindow : Window
{
    private static int CollapsedGapDip
    {
        get
        {
            try
            {
                var v = App.Settings.Current.SidebarCollapsedGap;
                return v < 0 ? 0 : v > MaxCollapsedGapDip ? MaxCollapsedGapDip : v;
            }
            catch
            {
                return CollapsedEdgeGapDip;
            }
        }
    }

    public static bool SuppressAutoCollapse
    {
        get => DateTime.Now < _suppressUntil;
        set => _suppressUntil = value ? DateTime.Now.AddSeconds(SuppressMaxSeconds) : DateTime.MinValue;
    }

    public static bool IsEdgePresent(string edge) => _pool.TryGetValue(edge, out var w) && w._visible;

    public static void CollapseAfterPopupsClosed()
    {
        foreach (var w in _pool.Values)
        {
            try
            {
                if (!w._visible || !w._expanded) continue;
                if (w._confirmFlyout is not null || w._securityFlyout is not null || w._pptFlyout is not null) continue;  
                if (App.Settings.Current.SidebarPinned) continue;
                w.Collapse();
            }
            catch { }
        }
    }

    public static void CollapseForCapture()
    {
        foreach (var w in _pool.Values)
        {
            try
            {
                if (!w._expanded) continue;
                w.Collapse(animate: false);               
            }
            catch { }
        }
    }

    public static void ApplyCollapsedGap()
    {
        foreach (var w in _pool.Values)
        {
            try { w.SnapToSetting(); }
            catch { }
        }
    }

    private static bool CompactCollapsed =>
        string.Equals(App.Settings.Current.SidebarDensity, "compact", StringComparison.OrdinalIgnoreCase);

    private void Present()
    {
        try
        {
            ApplyEdgeLayout();
            ApplySize();

            var hwnd = WindowNative.GetWindowHandle(this);

            
            HoldOpaqueForTransition();

            if (!_shownOnce)
            {
                _shownOnce = true;
                Activate();
            }
            else
            {
                
                ShowWindow(hwnd, SW_SHOW);
                SetForegroundWindow(hwnd);
            }

            _visible = true;
            Collapse(animate: false);                      

            if (_appWindow?.Presenter is OverlappedPresenter p) p.IsAlwaysOnTop = true;

            MoveToEdge();
            
            
            
            WindowChrome.RemoveBorder(hwnd, rounded: _expanded, dark: Root.ActualTheme == ElementTheme.Dark);
            RefreshWindowShape();                          
        }
        catch (Exception ex)
        {
            Log("显示失败: " + ex.Message);
        }
    }

    private void ApplyPanelBrush(bool opaque = false)
    {
        var solid = opaque;
        var dark = Root.ActualTheme == ElementTheme.Dark;
        Panel.Background = new SolidColorBrush(solid
            ? (dark ? Windows.UI.Color.FromArgb(255, 32, 32, 32)
                    : Windows.UI.Color.FromArgb(255, 243, 243, 243))
            : (dark ? Windows.UI.Color.FromArgb(95, 20, 20, 20)
                    : Windows.UI.Color.FromArgb(110, 255, 255, 255)));
    }

    private void HoldOpaqueForTransition(int frames = 8)
    {
        ApplyPanelBrush(opaque: true);
        try
        {
            var left = frames;
            EventHandler<object>? handler = null;
            handler = (_, _) =>
            {
                if (left-- > 0) return;
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= handler!;
                ApplyPanelBrush();
            };
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += handler;
        }
        catch
        {
            ApplyPanelBrush();       
        }
    }

    public static void ExpandForAutomation()
    {
        try { foreach (var w in SyncInstances()) w.Expand(); }
        catch (Exception ex) { Core.AppLog.Exception("sidebar", ex, "程序化展开侧边栏"); }
    }

    public static void CollapseForAutomation()
    {
        try { foreach (var w in SyncInstances()) w.Collapse(); }
        catch (Exception ex) { Core.AppLog.Exception("sidebar", ex, "程序化收起侧边栏"); }
    }

    private void ToggleExpanded()
    {
        if (_expanded) Collapse();
        else Expand();
    }

    private void Expand()
    {
        StopSlide();                                      
        _collapseEpoch++;                                 
        _expanded = true;
        ResetPanelOpacity();

        
        
        HoldOpaqueForTransition();

        CollapsedView.Visibility = Visibility.Collapsed;
        ExpandedView.Visibility = Visibility.Visible;
        
        Panel.BorderThickness = new Thickness(1);
        ApplyScrollLimit();                               

        
        
        
        
        SlideInFromEdge();
        Touch();
    }

    private void Collapse(bool animate = true)
    {
        // ⚠️ 收起时把浮层一并收掉：锚点按钮在展开面板里，面板一藏浮层就成了孤儿。
        CloseSidebarFlyouts();

        StopSlide();                                      
        _idle.Stop();

        
        
        if (!_expanded || ExpandedView.Visibility != Visibility.Visible || !animate)
        {
            FinishCollapse();
            return;
        }

        _expanded = false;                                
        var epoch = ++_collapseEpoch;
        
        if (SlideOutToEdge(() => { if (epoch == _collapseEpoch) FinishCollapse(fadeIn: true); })) return;
        FinishCollapse();                                 
    }

    private void FinishCollapse(bool fadeIn = false)
    {
        if (_expanded) return;

        
        if (fadeIn) SetPanelOpacity(0f);

        
        
        
        Panel.BorderThickness = new Thickness(0);

        ExpandedView.Visibility = Visibility.Collapsed;
        CollapsedView.Visibility = Visibility.Visible;

        
        
        
        
        
        
        
        
        PointInt32? slideFrom = null, slideTo = null;
        try
        {
            if (_appWindow is not null)
            {
                var size = CollapsedSize();
                var pos = EdgePosition(size.Width, size.Height);
                var startPos = fadeIn
                    ? OutwardOffset(pos, (IsFlat ? size.Height : size.Width) + 2)   
                    : pos;

                _appWindow.MoveAndResize(new RectInt32(startPos.X, startPos.Y, size.Width, size.Height));
                ApplyRoundRegion(size);                    

                if (fadeIn)
                {
                    slideFrom = startPos;
                    slideTo = pos;
                    _restRect = new Windows.Graphics.RectInt32(pos.X, pos.Y, size.Width, size.Height);  
                }
            }
        }
        catch (Exception ex)
        {
            Log("收尾落位失败: " + ex.Message);
        }

        if (fadeIn)
        {
            FadePanelToOpaque(CollapseSlideMs);
            if (slideFrom is { } f && slideTo is { } t) TweenWindow(f, t, CollapseSlideMs);
        }
        else ResetPanelOpacity();

        ReassertCollapsed();
    }

    private void ResetPanelOpacity() => SetPanelOpacity(1f);

    private void SetPanelOpacity(float value)
    {
        try
        {
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(Panel);
            visual.StopAnimation("Opacity");
            visual.Opacity = value;
        }
        catch { }
    }

    private void FadePanelToOpaque(double ms)
    {
        try
        {
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(Panel);
            var compositor = visual.Compositor;
            visual.StopAnimation("Opacity");

            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(1f, 1f, compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.2f, 0f), new Vector2(0f, 1f)));      
            fade.Duration = TimeSpan.FromMilliseconds(ms);
            visual.StartAnimation("Opacity", fade);
        }
        catch (Exception ex)
        {
            Log("抓手淡入失败: " + ex.Message);
            ResetPanelOpacity();                            
        }
    }

    private void ReassertCollapsed()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (_expanded || _appWindow is null) return;

                
                
                
                if (_slideFrame is not null) return;

                
                
                var size = CollapsedSize();
                var pos = EdgePosition(size.Width, size.Height);
                var now = _appWindow.Size;
                var at = _appWindow.Position;
                if (now.Width == size.Width && now.Height == size.Height
                    && Math.Abs(at.X - pos.X) <= 2 && Math.Abs(at.Y - pos.Y) <= 2) return;

                Log("兜底落位：尺寸/位置没对上，纠一次");
                _appWindow.MoveAndResize(new RectInt32(pos.X, pos.Y, size.Width, size.Height));
                ApplyRoundRegion(size);
            }
            catch (Exception ex)
            {
                Log("兜底落位失败: " + ex.Message);
            }
        });
    }

    private void Touch()
    {
        if (!_expanded || _pressed) return;
        if (App.Settings.Current.SidebarPinned) return;    
        _idle.Stop();
        _idle.Start();
    }

    private void Collapse_Click(object sender, RoutedEventArgs e) => Collapse();

    private void SlideInFromEdge()
    {
        if (_appWindow is null) return;
        StopSlide();                                     

        var size = PlannedSize();                        
        var finalPos = EdgePosition(size.Width, size.Height);
        _restRect = new Windows.Graphics.RectInt32(finalPos.X, finalPos.Y, size.Width, size.Height);   

        
        
        var start = OutwardOffset(finalPos, (int)((IsFlat ? size.Height : size.Width) / 2.0));

        
        
        try { _appWindow.MoveAndResize(new RectInt32(start.X, start.Y, size.Width, size.Height)); }
        catch (Exception ex) { Log("滑入落位失败: " + ex.Message); }
        ApplyRoundRegion(size);                           

        TweenWindow(start, finalPos, 220);
    }

    private void TweenWindow(PointInt32 from, PointInt32 to, double ms, Action? done = null)
    {
        if (_appWindow is null) return;
        StopSlide();

        var epoch = ++_slideEpoch;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var hwnd = WindowNative.GetWindowHandle(this);

        EventHandler<object> onFrame = (_, _) =>
        {
            if (epoch != _slideEpoch) return;                

            var t = Math.Clamp(sw.Elapsed.TotalMilliseconds / ms, 0, 1);
            var e = 1 - Math.Pow(1 - t, 3);              
            var x = (int)Math.Round(from.X + (to.X - from.X) * e);
            var y = (int)Math.Round(from.Y + (to.Y - from.Y) * e);
            _ = SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SwpNoSizeFlag | SwpNoZOrderFlag | SwpNoActivateFlag);

            if (t < 1) return;
            StopSlide();
            _ = SetWindowPos(hwnd, IntPtr.Zero, to.X, to.Y, 0, 0, SwpNoSizeFlag | SwpNoZOrderFlag | SwpNoActivateFlag);
            try { _restRect = new Windows.Graphics.RectInt32(to.X, to.Y, _appWindow.Size.Width, _appWindow.Size.Height); } catch { }
            done?.Invoke();                                  
        };
        _slideFrame = onFrame;
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += onFrame;

        
        var watchdog = DispatcherQueue.CreateTimer();
        watchdog.Interval = TimeSpan.FromMilliseconds(ms + 400);
        watchdog.IsRepeating = false;
        watchdog.Tick += (_, _) =>
        {
            if (epoch != _slideEpoch) return;
            StopSlide();
            _ = SetWindowPos(hwnd, IntPtr.Zero, to.X, to.Y, 0, 0, SwpNoSizeFlag | SwpNoZOrderFlag | SwpNoActivateFlag);
            try { _restRect = new Windows.Graphics.RectInt32(to.X, to.Y, _appWindow.Size.Width, _appWindow.Size.Height); } catch { }
            done?.Invoke();
        };
        _slideWatchdog = watchdog;
        watchdog.Start();
    }

    private bool SlideOutToEdge(Action done)
    {
        if (_appWindow is null) return false;
        StopSlide();

        var from = _appWindow.Position;
        var size = _appWindow.Size;

        
        
        
        
        
        var thickness = IsFlat ? size.Height : size.Width;
        var to = OutwardOffset(from, thickness + 2);
        TweenWindow(from, to, 240, done);
        return true;
    }

    private void StopSlide()
    {
        _slideEpoch++;                                    
        if (_slideFrame is not null)
        {
            try { Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= _slideFrame; } catch { }
            _slideFrame = null;
        }
        _slideWatchdog?.Stop();
        _slideWatchdog = null;
    }

    private void PlaySlideIn()
    {
        try
        {
            var v = ElementCompositionPreview.GetElementVisual(Panel);
            var compositor = v.Compositor;

            var from = IsFlat
                ? new Vector3(0, Edge == "top" ? -56f : 56f, 0)
                : new Vector3(Edge == "left" ? -56f : 56f, 0, 0);

            v.Offset = from;
            v.Opacity = 0.4f;

            var slide = compositor.CreateVector3KeyFrameAnimation();
            slide.InsertKeyFrame(1f, Vector3.Zero,
                compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f)));
            slide.Duration = TimeSpan.FromMilliseconds(190);
            v.StartAnimation("Offset", slide);

            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(1f, 1f);
            fade.Duration = TimeSpan.FromMilliseconds(190);
            v.StartAnimation("Opacity", fade);
        }
        catch (Exception ex)
        {
            Log("滑入动画失败: " + ex.Message);
        }
    }

    private int ExpandedHeight(int dipW, double limitH)
    {
        
        
        if (!HeightAuto && Columns <= 1) return (int)Math.Round(limitH);

        try
        {
            var want = MeasurePanelHeight(dipW);
            if (want > 1) return (int)Math.Min(Math.Ceiling(want) + 2, limitH);   
        }
        catch (Exception ex)
        {
            Log("量展开面板高度失败: " + ex.Message);
        }

        
        var cols = Math.Max(1, Columns);
        var rows = Math.Max(1, (int)Math.Ceiling(Math.Max(1, _toolButtons.Count) / (double)cols));
        var fn = VisibleFooterCount();
        
        var fcols = Math.Max(1, Math.Min(cols, fn));
        var frows = fn > 0 ? (int)Math.Ceiling(fn / (double)fcols) : 0;
        var above = TopSoftwareBarHeight();
        var body = 34 + above + rows * (ToolButtonH + ToolGap) + (frows > 0 ? 10 + frows * (FooterButtonH + 2) : 0) + 14;
        return (int)Math.Min(body, limitH);
    }

    private SizeInt32 CollapsedSize()
    {
        var scale = Scale();
        var thick = CompactCollapsed ? CollapsedCompactThicknessDip : CollapsedThicknessDip;
        var len = CompactCollapsed ? CollapsedCompactLengthDip : CollapsedLengthDip;
        var dipW = IsFlat ? len : thick;
        var dipH = IsFlat ? thick : len;
        return new SizeInt32((int)Math.Round(dipW * scale), (int)Math.Round(dipH * scale));
    }
}