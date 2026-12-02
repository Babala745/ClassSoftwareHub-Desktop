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
    private static double SingleColumnMaxHeightRatio
    {
        get
        {
            try
            {
                var v = App.Settings.Current.SidebarHeightRatio;
                
                if (double.IsNaN(v) || v <= 0) return DefaultHeightRatio;
                return Math.Clamp(v, MinHeightRatio, MaxHeightRatio);
            }
            catch
            {
                return DefaultHeightRatio;
            }
        }
    }

    private static bool HeightAuto
    {
        get
        {
            try { return App.Settings.Current.SidebarHeightAuto; }
            catch { return true; }
        }
    }

    private static int FooterDipFor(int visible) =>
        visible <= 0 ? 0 : (int)Math.Round(FooterBaseDip * visible / 5.0);

    private readonly List<Button> _toolButtons = new();

    public static string CurrentEdge
    {
        get
        {
            try
            {
                var inst = AnchorInstance();
                if (inst is not null) return inst._edge;

                
                var want = DesiredEdges();
                return want.Contains("right") ? "right" : want[0];
            }
            catch
            {
                return "right";
            }
        }
    }

    private static string FreeEdgeSetting => App.Settings.Current.SidebarFreeEdge switch
    {
        "left" or "top" or "bottom" => App.Settings.Current.SidebarFreeEdge,
        _ => "right",
    };

    private string Edge => _edge;

    private bool IsFlat => _edge is "top" or "bottom";

    private static bool CompactBody
    {
        get
        {
            var v = App.Settings.Current.SidebarExpandedDensity;
            if (string.Equals(v, "compact", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(v, "standard", StringComparison.OrdinalIgnoreCase)) return false;
            return CompactCollapsed;
        }
    }

    private int Columns => IsFlat ? 1 : (App.Settings.Current.SidebarColumns == 3 ? 3 : 1);

    private bool PinnedAbove =>
        !IsFlat && string.Equals(App.Settings.Current.SidebarPinnedPosition, "top", StringComparison.OrdinalIgnoreCase);

    private static int CellWidth => BarWidth - 12;

    private static int ToolButtonH => CompactBody ? 40 : 52;

    private static double ToolIcon => CompactBody ? 16 : 20;

    private static double ToolLabel => CompactBody ? 9.5 : 11;

    private static int ToolGap => CompactBody ? 2 : 3;

    private static int FooterButtonH => CompactBody ? 36 : 44;

    private static int FlatMinLength => CompactBody ? 380 : PanelLengthFlatDip;

    private static bool IsFreeMode => App.Settings.Current.SidebarMode == "free";

    private static bool IsDual => !IsFreeMode && App.Settings.Current.SidebarEdge == "both";

    private ToolSidebarWindow? Partner()
    {
        if (!IsDual) return null;
        var other = _edge == "left" ? "right" : "left";
        return _pool.TryGetValue(other, out var w) ? w : null;
    }

    private void Configure()
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hwnd));
            _appWindow.Title = "工具侧边栏";
            _appWindow.Closing += (_, _) => Core.AppLog.Info("exit", $"侧边栏 Closing edge={_edge}");

            _appWindow.IsShownInSwitchers = false;          

            if (_appWindow.Presenter is OverlappedPresenter p)
            {
                p.SetBorderAndTitleBar(false, false);       
                p.IsResizable = false;
                p.IsMaximizable = false;
                p.IsMinimizable = false;
                p.IsAlwaysOnTop = true;                    
            }

            var ex = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(ex | WsExToolWindow));

            
            
            
            SystemBackdrop = new DesktopAcrylicBackdrop();
            ApplyPanelBrush();
            ThemeHost.Apply(Root, external: true);         
            BuildToolButtons();                            
            Root.PointerMoved += (_, _) => Touch();
            Root.PointerPressed += (_, _) => Touch();

            Activated += (_, args) =>
            {
                
                if (args.WindowActivationState == WindowActivationState.Deactivated
                    && _expanded && !_pressed && !App.Settings.Current.SidebarPinned && !SuppressAutoCollapse)
                    Collapse();
            };
            Root.ActualThemeChanged += (_, _) =>
            {
                ApplyPanelBrush();
                UpdatePinVisual();                         
                
                try
                {
                    WindowChrome.RemoveBorder(WindowNative.GetWindowHandle(this), rounded: _expanded,
                                              dark: Root.ActualTheme == ElementTheme.Dark);
                    RefreshWindowShape();                  
                }
                catch { }
            };

            ApplyEdgeLayout();
        }
        catch (Exception ex)
        {
            Log("初始化失败: " + ex.Message);
        }
    }

    private static Windows.UI.Color AccentColor() =>
        new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);

    private void AddPinnedPlaceholder(int index, int cols, int rowOffset)
    {
        var content = new StackPanel { Spacing = 3 };
        content.Children.Add(new FontIcon
        {
            Glyph = "\uE710",
            FontSize = ToolIcon,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        content.Children.Add(new TextBlock
        {
            Text = "添加应用",
            FontSize = ToolLabel,
            HorizontalAlignment = HorizontalAlignment.Center,
        });

        var button = new Button
        {
            MinWidth = 0,
            MinHeight = ToolButtonH,
            Padding = new Thickness(0, CompactBody ? 4 : 8, 0, CompactBody ? 4 : 8),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = content,
        };
        ToolTipService.SetToolTip(button, "去「侧边布局」添加快捷应用");
        button.Click += (_, _) =>
        {
            App.MainWindow?.ShowFromTray();
            App.MainWindow?.Shell.NavigateTo("sidebar");
        };

        Grid.SetRow(button, rowOffset + index / cols);
        Grid.SetColumn(button, index % cols);
        ToolStack.Children.Add(button);
        _toolButtons.Add(button);
    }

    private PointInt32 WindowRectNow()
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r))
                return new PointInt32(r.Left, r.Top);
        }
        catch { }

        return _appWindow?.Position ?? new PointInt32(0, 0);
    }

    private double DpiScaleOf()
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            if (hwnd != IntPtr.Zero)
            {
                var dpi = GetDpiForWindow(hwnd);
                if (dpi > 0) return dpi / 96.0;
            }
        }
        catch { }

        return 1.0;
    }

    private void FollowPartner(int myY, int myHeight)
    {
        var other = Partner();
        if (other is null) return;
        try
        {
            var work = DisplayArea.Primary.WorkArea;
            var free = Math.Max(0, work.Height - myHeight);
            _liveRatio = free <= 0 ? 0.5 : Math.Clamp((myY - work.Y) / (double)free, 0, 1);

            
            
            
            
            other._liveRatio = _liveRatio;
            other.MoveToEdge(verify: false);
        }
        catch (Exception ex)
        {
            Log("联动对面失败: " + ex.Message);
        }
    }

    private void ApplyBodyLayout()
    {
        var flat = IsFlat;
        var above = !flat && PinnedAbove && HasPinnedApps;

        // 竖排时工具那行吃掉剩余高度；横条时整条高度由内容决定。
        ToolsRow.Height = flat ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        BodyArea.RowSpacing = flat || above ? 3 : 0;
        BodyArea.ColumnSpacing = 0;

        if (flat)
        {
            Place(ToolsScroll, row: 0, col: 0, rowSpan: 1, colSpan: 2);
            Place(SoftwarePane, row: 1, col: 0, rowSpan: 1, colSpan: 2);
            Place(Sep, row: 2, col: 0, rowSpan: 1, colSpan: 2);
            Place(FooterStack, row: 3, col: 0, rowSpan: 1, colSpan: 2);
            SetPaneDivider(new Thickness(0));   // 下面紧跟分隔线，不再多画一条
            return;
        }

        if (above)
        {
            Place(SoftwarePane, row: 0, col: 0, rowSpan: 1, colSpan: 2);
            Place(ToolsScroll, row: 1, col: 0, rowSpan: 1, colSpan: 2);
            Place(Sep, row: 2, col: 0, rowSpan: 1, colSpan: 2);
            Place(FooterStack, row: 3, col: 0, rowSpan: 1, colSpan: 2);
            SetPaneDivider(new Thickness(0, 0, 0, 1));
            return;
        }

        // 竖排·软件栏在左：左列从工具上方一直贯穿到操作按钮下方。
        Place(SoftwarePane, row: 1, col: 0, rowSpan: 3, colSpan: 1);
        Place(ToolsScroll, row: 1, col: 1, rowSpan: 1, colSpan: 1);
        Place(Sep, row: 2, col: 1, rowSpan: 1, colSpan: 1);
        Place(FooterStack, row: 3, col: 1, rowSpan: 1, colSpan: 1);
        SetPaneDivider(new Thickness(0, 0, 1, 0));

        static void Place(FrameworkElement el, int row, int col, int rowSpan, int colSpan)
        {
            Grid.SetRow(el, row);
            Grid.SetColumn(el, col);
            Grid.SetRowSpan(el, rowSpan);
            Grid.SetColumnSpan(el, colSpan);
        }
    }

    private void ApplyEdgeLayout()
    {
        try
        {
            var edge = Edge;
            var flat = edge is "top" or "bottom";

            
            
            
            GripStack.Orientation = flat ? Orientation.Horizontal : Orientation.Vertical;
            var gripLong = CompactCollapsed ? 34 : 48;
            var gripStub = CompactCollapsed ? 4 : 5;
            Grip.Width = flat ? gripLong : gripStub;
            Grip.Height = flat ? gripStub : gripLong;

            
            TitleRow.Visibility = flat || CompactBody ? Visibility.Collapsed : Visibility.Visible;

            // 横条时整条高度是固定的，让内容自然排开；竖排时留出可滚动的剩余空间。
            BodyRow.Height = flat ? GridLength.Auto : new GridLength(1, GridUnitType.Star);

            ApplyBodyLayout();

            
            ToolStack.ColumnSpacing = flat ? 8 : ToolGap;
            ToolStack.RowSpacing = flat ? 8 : ToolGap;
            ToolStack.HorizontalAlignment = flat ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;

            Sep.Margin = flat ? new Thickness(10, 4, 10, 4) : new Thickness(2, 3, 2, 3);

            
            
            var footerGap = flat ? FooterFlatSpacingDip : 2;
            FooterStack.ColumnSpacing = footerGap;
            FooterStack.RowSpacing = footerGap;
            FooterStack.HorizontalAlignment = flat ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;

            
            
            
            
            
            var hiddenFooter = App.Settings.Current.SidebarFooterHidden ?? Array.Empty<string>();
            foreach (var (key, btn) in FooterItems())
                btn.Visibility = hiddenFooter.Contains(key) ? Visibility.Collapsed : Visibility.Visible;

            var footerCount = VisibleFooterCount();
            FooterStack.Visibility = footerCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            Sep.Visibility = footerCount > 0 ? Visibility.Visible : Visibility.Collapsed;

            
            LayFooter(flat);

            
            foreach (var b in _toolButtons)
            {
                b.MinWidth = flat ? (CompactBody ? 56 : 64) : 0;
                b.MinHeight = flat ? (CompactBody ? 42 : 48) : ToolButtonH;
                b.Padding = flat
                    ? new Thickness(4, 6, 4, 6)
                    : new Thickness(0, CompactBody ? 4 : 8, 0, CompactBody ? 4 : 8);
            }
            foreach (var (_, b) in FooterItems())
            {
                b.MinWidth = flat ? (CompactBody ? 88 : FooterFlatButtonWidthDip) : 0;
                
                b.MinHeight = flat ? (CompactBody ? 28 : 32) : FooterButtonH;
                b.Padding = flat ? new Thickness(6, 2, 6, 2) : new Thickness(8, 4, 8, 4);
                b.HorizontalContentAlignment = flat ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            }

            ApplyFooterContent(flat);

            
            ToolsScroll.VerticalScrollMode = flat ? ScrollMode.Disabled : ScrollMode.Auto;
            ToolsScroll.VerticalScrollBarVisibility = flat ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            ToolsScroll.HorizontalScrollMode = flat ? ScrollMode.Auto : ScrollMode.Disabled;
            ToolsScroll.HorizontalScrollBarVisibility = flat ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            ApplyScrollLimit();
            if (_foldIcon is not null)
            {
                
                var dir = edge;
                _foldIcon.Glyph = dir switch
                {
                    "left" => "\uE76C",      
                    "top" => "\uE70D",       
                    "bottom" => "\uE70E",    
                    _ => "\uE76B",           
                };
            }
        }
        catch (Exception ex)
        {
            Log("排版失败: " + ex.Message);
        }
    }

    private void LayFooter(bool flat)
    {
        FooterStack.RowDefinitions.Clear();
        FooterStack.ColumnDefinitions.Clear();
        FooterStack.Children.Clear();

        var visible = FooterItems().Where(x => x.Btn.Visibility == Visibility.Visible).ToArray();
        var n = visible.Length;
        if (n == 0) return;

        
        var cols = flat ? n : Math.Max(1, Math.Min(Columns, n));
        var rows = (int)Math.Ceiling(n / (double)cols);

        for (var c = 0; c < cols; c++)
            FooterStack.ColumnDefinitions.Add(new ColumnDefinition
            {
                
                Width = flat ? GridLength.Auto : new GridLength(1, GridUnitType.Star),
            });
        for (var r = 0; r < rows; r++)
            FooterStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var i = 0;
        foreach (var (_, btn) in FooterItems())
        {
            if (btn.Visibility != Visibility.Visible) continue;      
            Grid.SetRow(btn, i / cols);
            Grid.SetColumn(btn, i % cols);
            FooterStack.Children.Add(btn);
            i++;
        }
    }

    private void SetFooterImageButton(Button b, string label, bool flat)
    {
        var text = new TextBlock
        {
            Text = label,
            FontSize = flat ? 11 : (CompactBody ? 9.5 : 10.5),
            VerticalAlignment = VerticalAlignment.Center
        };
        var img = new Image
        {
            Source = AppIconImage(),
            Width = flat ? 14 : (CompactBody ? 14 : 17),
            Height = flat ? 14 : (CompactBody ? 14 : 17),
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        if (flat)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            row.Children.Add(img);
            row.Children.Add(text);
            b.Content = row;
        }
        else
        {
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var col = new StackPanel { Spacing = 2 };
            col.Children.Add(img);
            col.Children.Add(text);
            b.Content = col;
        }
    }

    private void SetFooterButton(Button b, string glyph, string label, bool flat, out FontIcon icon)
    {
        var text = new TextBlock
        {
            Text = label,
            FontSize = flat ? 11 : (CompactBody ? 9.5 : 10.5),
            VerticalAlignment = VerticalAlignment.Center
        };
        icon = new FontIcon
        {
            Glyph = glyph,
            FontSize = flat ? 13 : (CompactBody ? 13 : 15),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        if (flat)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            row.Children.Add(icon);
            row.Children.Add(text);
            b.Content = row;
        }
        else
        {
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var col = new StackPanel { Spacing = 2 };
            col.Children.Add(icon);
            col.Children.Add(text);
            b.Content = col;
        }
    }

    private double Scale()
    {
        try
        {
            var dpi = GetDpiForWindow(WindowNative.GetWindowHandle(this));
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }
        catch { return 1.0; }
    }

    private SizeInt32 PlannedSize()
    {
        var scale = Scale();
        if (!_expanded) return CollapsedSize();

        var footerCount = VisibleFooterCount();
        var lim = ExpandedLimits();
        int dipW, dipH;

        if (IsFlat)
        {
            
            
            
            var count = Math.Max(1, _toolButtons.Count);
            var cell = CompactBody ? 56 : 64;
            var toolsRow = count * cell + (count - 1) * 8 + FlatRowPadDip;
            var footerCell = CompactBody ? 88 : FooterFlatButtonWidthDip;
            var footerRow = footerCount > 0
                ? footerCount * footerCell + (footerCount - 1) * FooterFlatSpacingDip + FlatRowPadDip
                : 0;

            dipW = (int)Math.Min(Math.Max(Math.Max(FlatMinLength, toolsRow), footerRow), lim.W);
            dipH = (int)Math.Round(FlatPlannedHeight(dipW, lim.H));
        }
        else
        {
            
            var cols = Columns;
            dipW = (cols > 1 ? cols * CellWidth + (cols - 1) * ToolGap + 12 : BarWidth) + SoftwareBarWidth;
            dipH = ExpandedHeight(dipW, lim.H);
        }

        return new SizeInt32((int)Math.Round(dipW * scale), (int)Math.Round(dipH * scale));
    }

    private double FlatPlannedHeight(int dipW, double limitH)
    {
        try
        {
            ExpandedView.Measure(new Windows.Foundation.Size(dipW, double.PositiveInfinity));
            var want = ExpandedView.DesiredSize.Height;
            if (want > 1) return Math.Min(Math.Ceiling(want) + 2, limitH);
        }
        catch (Exception ex)
        {
            Log("量横条高度失败: " + ex.Message);
        }

        var h = 11 + (CompactBody ? 42 : 48);
        if (HasPinnedApps) h += 3 + (CompactBody ? 40 : 44);
        if (VisibleFooterCount() > 0) h += 9 + (CompactBody ? 28 : 32);
        return Math.Min(h, limitH);
    }

    private double MeasurePanelHeight(int dipW)
    {
        var pinInColumn = !IsFlat && !(PinnedAbove && HasPinnedApps);
        var cap = SoftwarePane.MaxHeight;
        if (pinInColumn) SoftwarePane.MaxHeight = 0;
        try
        {
            ExpandedView.Measure(new Windows.Foundation.Size(dipW, double.PositiveInfinity));
            return ExpandedView.DesiredSize.Height;
        }
        finally
        {
            if (pinInColumn) SoftwarePane.MaxHeight = cap;
        }
    }

    private void ApplySize()
    {
        if (_appWindow is null) return;
        try
        {
            ApplyScrollLimit();
            var size = PlannedSize();
            _appWindow.Resize(size);
            ApplyRoundRegion(size);                        
        }
        catch (Exception ex)
        {
            Log("改尺寸失败: " + ex.Message);
        }
    }

    private void ApplyRoundRegion(SizeInt32 size)
    {
        if (_appWindow is null) return;
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            var collapsed = !_expanded;

            if (Core.SystemInfo.IsWin11 && !collapsed)
            {
                
                Core.WindowChrome.ClearRoundRegion(hwnd);
                Core.WindowChrome.SetRounded(hwnd, rounded: true);
                return;
            }

            
            if (Core.SystemInfo.IsWin11) Core.WindowChrome.SetRounded(hwnd, rounded: false);

            var radius = (int)Math.Round(8 * Scale());     
            Core.WindowChrome.SetRoundRegion(hwnd, size.Width, size.Height, radius);
        }
        catch (Exception ex)
        {
            Log("圆角区域失败: " + ex.Message);
        }
    }

    private PointInt32 EdgePosition(int width, int height)
    {
        var work = DisplayArea.Primary.WorkArea;

        var edge = Edge;
        var flat = edge is "top" or "bottom";

        var alongLen = flat ? work.Width : work.Height;
        var myLen = flat ? width : height;
        var free = Math.Max(0, alongLen - myLen);

        
        
        
        var offset = _liveRatio < 0 ? free / 2.0 : Math.Clamp(_liveRatio * free, 0, free);

        
        
        
        var gap = _expanded ? 0 : (int)Math.Round(CollapsedGapDip * Scale());

        return edge switch
        {
            "left" => new PointInt32(work.X + gap, (int)Math.Round(work.Y + offset)),
            "top" => new PointInt32((int)Math.Round(work.X + offset), work.Y + gap),
            "bottom" => new PointInt32((int)Math.Round(work.X + offset), work.Y + work.Height - height - gap),
            _ => new PointInt32(work.X + work.Width - width - gap, (int)Math.Round(work.Y + offset))
        };
    }

    private PointInt32 OutwardOffset(PointInt32 p, int dist)
    {
        if (dist < 1) dist = 1;

        return Edge switch
        {
            "left" => new PointInt32(p.X - dist, p.Y),
            "top" => new PointInt32(p.X, p.Y - dist),
            "bottom" => new PointInt32(p.X, p.Y + dist),
            _ => new PointInt32(p.X + dist, p.Y)
        };
    }

    private void MoveToEdge(bool verify = true)
    {
        if (_appWindow is null) return;
        try
        {
            
            var size = PlannedSize();
            var pos = EdgePosition(size.Width, size.Height);
            var x = pos.X;
            var y = pos.Y;

            if (!verify)
            {
                _appWindow.Move(pos);
                return;
            }

            
            var target = new PointInt32(x, y);
            for (var i = 0; i < 4; i++)
            {
                _appWindow.Move(target);
                var now = _appWindow.Position;
                var dx = x - now.X;
                var dy = y - now.Y;
                if (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 2) break;
                target = new PointInt32(target.X + dx, target.Y + dy);
            }
        }
        catch (Exception ex)
        {
            Log("贴边失败: " + ex.Message);
        }
    }
    private void SetPaneDivider(Thickness thickness) => SoftwarePane.BorderThickness = thickness;

    private void ApplyScrollLimit()
    {
        try
        {
            if (!_expanded) return;
            var scale = Scale();
            var work = DisplayArea.Primary.WorkArea;

            if (IsFlat)
            {
                var chrome = 12 + 24;                                    
                ToolsScroll.MaxWidth = Math.Max(120, work.Width / scale - 32 - chrome);
                ToolsScroll.MaxHeight = double.PositiveInfinity;
                ToolsScroll.MinHeight = 0;                               
            }
            else
            {
                var title = TitleRow.Visibility == Visibility.Visible ? 26 : 0;
                
                
                var fn = VisibleFooterCount();
                var fcols = Math.Max(1, Math.Min(Columns, fn));
                var frows = fn > 0 ? (int)Math.Ceiling(fn / (double)fcols) : 0;
                var footer = frows > 0 ? frows * FooterButtonH + (frows - 1) * 2 : 0;

                // 快捷应用摆在工具上方时，上面那条要单独留出高度（按实际行数，最多三行）。
                var above = TopSoftwareBarHeight();

                var chrome = title + 7 + footer + 17 + 9 + above;
                var max = Math.Max(120, ExpandedLimits().H - chrome);
                ToolsScroll.MaxHeight = max;
                
                
                
                ToolsScroll.MinHeight = !HeightAuto && Columns <= 1 ? max : 0;
                ToolsScroll.MaxWidth = double.PositiveInfinity;
            }
        }
        catch (Exception ex)
        {
            Log("算滚动范围失败: " + ex.Message);
        }
    }

    private void RefreshWindowShape()
    {
        try { ApplyRoundRegion(_expanded ? PlannedSize() : CollapsedSize()); }
        catch (Exception ex) { Log("刷新窗口形状失败: " + ex.Message); }
    }

    private void SnapToSetting()
    {
        ApplyEdgeLayout();
        ApplySize();
        MoveToEdge();
    }

}