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
    private static bool HasPinnedApps
    {
        get
        {
            var settings = App.Settings.Current;
            if ((settings.PinnedApps?.Count ?? 0) == 0) return false;

            return (settings.SidebarModuleIds ?? Array.Empty<string>())
                .Any(id => SidebarModules.Find(id)?.Kind == SidebarModuleKinds.Pinned);
        }
    }

    private int SoftwareBarWidth
    {
        get
        {
            if (!HasPinnedApps) return 0;
            if (IsFlat || PinnedAbove) return 0;

            return CellWidth + 1;   // +1 是右侧分隔线
        }
    }

    private void RebuildModules()
    {
        try
        {
            BuildToolButtons();
            ApplyEdgeLayout();
            ApplySize();
            MoveToEdge();
        }
        catch (Exception ex)
        {
            Log("重建模块失败: " + ex.Message);
        }
    }

    private void BuildToolButtons()
    {
        ToolStack.Children.Clear();
        ToolStack.RowDefinitions.Clear();
        ToolStack.ColumnDefinitions.Clear();
        _toolButtons.Clear();

        var settings = App.Settings.Current;
        var modules = new List<SidebarModule>();
        foreach (var id in settings.SidebarModuleIds ?? Array.Empty<string>())
        {
            if (SidebarModules.Find(id) is { } found) modules.Add(found);
        }

        var pinnedModule = modules.FirstOrDefault(m => m.Kind == SidebarModuleKinds.Pinned);
        var pinnedApps = new List<PinnedApp>();
        if (pinnedModule is not null)
        {
            PinnedAppLauncher.EnsureIds();
            pinnedApps = settings.PinnedApps ?? new List<PinnedApp>();
        }

        // 快捷应用一律独立成栏：竖排是左边一列，横条是左边一段（2026-11-22）。
        if (pinnedModule is not null) modules.Remove(pinnedModule);

        var cells = modules.Count;
        var cols = IsFlat
            ? Math.Max(1, cells)
            : Math.Max(1, Math.Min(Columns, Math.Max(1, cells)));
        var rows = Math.Max(1, (int)Math.Ceiling(cells / (double)cols));

        for (var c = 0; c < cols; c++)
        {
            ToolStack.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = IsFlat ? GridLength.Auto : new GridLength(1, GridUnitType.Star),
            });
        }
        for (var r = 0; r < rows; r++)
            ToolStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var i = 0;
        foreach (var m in modules)
        {
            AddModuleButton(m, i, cols, 0);
            i++;
        }

        if (cells == 0)
        {
            var tip = new TextBlock
            {
                Text = "还没选模块\n去「侧边布局」挑几个",
                FontSize = 11,
                Opacity = 0.7,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(2, 6, 2, 6)
            };
            Grid.SetRow(tip, 0);
            Grid.SetColumn(tip, 0);
            ToolStack.Children.Add(tip);
        }

        BuildSoftwareButtons(pinnedModule, pinnedApps);
    }

    private void BuildSoftwareButtons(SidebarModule? pinnedModule, List<PinnedApp> pinnedApps)
    {
        SoftwareStack.Children.Clear();
        SoftwareStack.RowDefinitions.Clear();
        SoftwareStack.ColumnDefinitions.Clear();

        if (pinnedModule is null || pinnedApps.Count == 0)
        {
            SoftwarePane.Visibility = Visibility.Collapsed;
            SoftwarePane.Width = double.NaN;
            SoftwarePane.HorizontalAlignment = HorizontalAlignment.Stretch;
            return;
        }

        SoftwarePane.Visibility = Visibility.Visible;

        if (IsFlat)
        {
            BuildFlatSoftwareBar(pinnedApps);
            return;
        }

        if (PinnedAbove)
        {
            BuildTopSoftwareBar(pinnedApps);
            return;
        }

        BuildSideSoftwareBar(pinnedApps);
    }

    private void BuildSideSoftwareBar(List<PinnedApp> apps)
    {
        SoftwarePane.Width = CellWidth + 1;
        SoftwarePane.HorizontalAlignment = HorizontalAlignment.Stretch;
        SoftwareScroll.HorizontalScrollMode = ScrollMode.Disabled;
        SoftwareScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        SoftwareScroll.VerticalScrollMode = ScrollMode.Auto;
        SoftwareScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        SoftwareScroll.MaxWidth = double.PositiveInfinity;
        SoftwareScroll.MaxHeight = double.PositiveInfinity;
        SoftwareStack.HorizontalAlignment = HorizontalAlignment.Stretch;

        SoftwareStack.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });

        for (var i = 0; i < apps.Count; i++)
        {
            SoftwareStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var button = BuildSoftwareTile(apps[i]);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetRow(button, i);
            Grid.SetColumn(button, 0);
            SoftwareStack.Children.Add(button);
        }
    }

    private void BuildTopSoftwareBar(List<PinnedApp> apps)
    {
        var cols = Math.Max(1, Columns);

        SoftwarePane.Width = double.NaN;
        SoftwarePane.HorizontalAlignment = HorizontalAlignment.Stretch;
        SoftwareScroll.HorizontalScrollMode = ScrollMode.Disabled;
        SoftwareScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        SoftwareScroll.VerticalScrollMode = ScrollMode.Auto;
        SoftwareScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        SoftwareScroll.MaxWidth = double.PositiveInfinity;
        SoftwareScroll.MaxHeight = double.PositiveInfinity;
        SoftwareStack.HorizontalAlignment = HorizontalAlignment.Stretch;

        for (var c = 0; c < cols; c++)
            SoftwareStack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var rows = Math.Max(1, (int)Math.Ceiling(apps.Count / (double)cols));
        for (var r = 0; r < rows; r++)
            SoftwareStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var i = 0; i < apps.Count; i++)
        {
            var button = BuildSoftwareTile(apps[i]);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetRow(button, i / cols);
            Grid.SetColumn(button, i % cols);
            SoftwareStack.Children.Add(button);
        }

        // 量一行真实高度。按钮这时还没进可视树、模板没套上，DesiredSize 只停在 MinHeight、
        // 不含上下内边距，所以取内容面板的高度再加内边距（与 BuildSoftwareTile 的 Padding 同口径）。
        SoftwareStack.Measure(new Windows.Foundation.Size(cols * (CellWidth + ToolGap), double.PositiveInfinity));
        var contentH = SoftwareStack.DesiredSize.Height;
        var padV = CompactBody ? 4 : 8;
        var rowFromContent = SoftwareStack.Children[0] is Button probe && probe.Content is StackPanel probeStack
            ? probeStack.DesiredSize.Height + padV * 2
            : 0;
        _topBarRowH = rowFromContent > 1
            ? Math.Ceiling(Math.Max(ToolButtonH, rowFromContent))
            : (contentH > 1 ? Math.Ceiling(contentH / rows) : ToolButtonH);
        _topBarRows = rows;

        SoftwareScroll.MaxHeight = rows <= TopSoftwareMaxRows
            ? double.PositiveInfinity
            : _topBarRowH * TopSoftwareMaxRows;
    }

    private double TopSoftwareBarHeight()
    {
        if (IsFlat || !PinnedAbove || !HasPinnedApps || _topBarRows <= 0) return 0;
        var rows = Math.Min(_topBarRows, TopSoftwareMaxRows);
        var rowH = _topBarRowH > 1 ? _topBarRowH : ToolButtonH + ToolGap;
        return rows * rowH + 3;
    }

    private void BuildFlatSoftwareBar(List<PinnedApp> apps)
    {
        SoftwarePane.Width = double.NaN;
        SoftwarePane.HorizontalAlignment = HorizontalAlignment.Stretch;
        SoftwareScroll.MaxHeight = double.PositiveInfinity;
        SoftwareScroll.MinHeight = 0;
        SoftwareScroll.MaxWidth = double.PositiveInfinity;
        SoftwareScroll.HorizontalScrollMode = ScrollMode.Auto;
        SoftwareScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        SoftwareScroll.VerticalScrollMode = ScrollMode.Disabled;
        SoftwareScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;

        // 整条横条里工具是居中的，快捷应用也一样居中，不留左边一坨右边空着。
        SoftwareStack.HorizontalAlignment = HorizontalAlignment.Center;

        SoftwareStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var i = 0; i < apps.Count; i++)
        {
            SoftwareStack.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var button = BuildSoftwareTile(apps[i], compact: true);
            Grid.SetRow(button, 0);
            Grid.SetColumn(button, i);
            SoftwareStack.Children.Add(button);
        }
    }

    private Button BuildSoftwareTile(PinnedApp app, bool compact = false)
    {
        var iconHost = new Grid
        {
            Width = ToolIcon + 6,
            Height = ToolIcon + 6,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var glyph = new FontIcon
        {
            Glyph = "\uE731",
            FontSize = ToolIcon,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var image = new Image
        {
            Width = ToolIcon,
            Height = ToolIcon,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };

        iconHost.Children.Add(glyph);
        iconHost.Children.Add(image);
        LoadPinnedIcon(image, glyph, app.Path);

        var content = new StackPanel { Spacing = compact ? 0 : 3 };
        content.Children.Add(iconHost);

        if (!compact)
        {
            content.Children.Add(new TextBlock
            {
                Text = PinnedAppLauncher.DisplayName(app),
                FontSize = ToolLabel,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(40, CellWidth - 10),
            });
        }

        var button = new Button
        {
            Tag = $"pinapp:{app.Id}",
            Width = compact ? 44 : double.NaN,
            Height = compact ? 40 : double.NaN,
            MinWidth = 0,
            MinHeight = compact ? 0 : ToolButtonH,
            Padding = compact ? new Thickness(0) : new Thickness(0, CompactBody ? 4 : 8, 0, CompactBody ? 4 : 8),
            Margin = compact ? new Thickness(2, 0, 2, 0) : new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = content,
        };

        ToolTipService.SetToolTip(button, PinnedAppLauncher.DisplayName(app) + "\n" + app.Path);
        button.Click += PinnedApp_Click;

        var flyout = new MenuFlyout();
        var open = new MenuFlyoutItem { Text = "打开", Tag = $"pinapp:{app.Id}" };
        open.Click += PinnedApp_Click;
        var remove = new MenuFlyoutItem { Text = "从侧边栏移除", Tag = $"pinapp:{app.Id}" };
        remove.Click += PinnedApp_Remove_Click;
        flyout.Items.Add(open);
        flyout.Items.Add(remove);
        button.ContextFlyout = flyout;

        return button;
    }

    private void AddModuleButton(SidebarModule m, int index, int cols, int rowOffset)
    {
        var content = new StackPanel { Spacing = 3 };
        content.Children.Add(new FontIcon
        {
            Glyph = m.Glyph,
            FontSize = ToolIcon,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        content.Children.Add(new TextBlock
        {
            Text = LabelOf(m),
            FontSize = ToolLabel,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 84
        });

        var btn = new Button
        {
            Tag = m.Id,
            MinWidth = 0,
            MinHeight = ToolButtonH,
            Padding = new Thickness(0, CompactBody ? 4 : 8, 0, CompactBody ? 4 : 8),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = content
        };
        ToolTipService.SetToolTip(btn, m.Note ?? m.Name);

        // 所有工具按钮统一走 Click。（旧的 IsHold「按住」分支恒 false，
        // 是纯死代码，已连同 TeachingActions.End / EndHold 一起删除。）
        btn.Click += Tool_Click;

        Grid.SetRow(btn, rowOffset + index / cols);
        Grid.SetColumn(btn, index % cols);
        ToolStack.Children.Add(btn);
        _toolButtons.Add(btn);
    }

    private void AddPinnedButton(PinnedApp app, int index, int cols, int rowOffset)
    {
        var content = new StackPanel { Spacing = 3 };
        var iconHost = new Grid
        {
            Width = ToolIcon + 4,
            Height = ToolIcon + 4,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var glyph = new FontIcon
        {
            Glyph = "\uE731",
            FontSize = ToolIcon,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var image = new Image
        {
            Width = ToolIcon,
            Height = ToolIcon,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        iconHost.Children.Add(glyph);
        iconHost.Children.Add(image);
        content.Children.Add(iconHost);
        LoadPinnedIcon(image, glyph, app.Path);
        content.Children.Add(new TextBlock
        {
            Text = PinnedAppLauncher.DisplayName(app),
            FontSize = ToolLabel,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 84,
        });

        var button = new Button
        {
            Tag = $"pinapp:{app.Id}",
            MinWidth = 0,
            MinHeight = ToolButtonH,
            Padding = new Thickness(0, CompactBody ? 4 : 8, 0, CompactBody ? 4 : 8),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = content,
        };
        ToolTipService.SetToolTip(button, "快捷应用：" + app.Path);
        button.Click += PinnedApp_Click;

        var flyout = new MenuFlyout();
        var open = new MenuFlyoutItem { Text = "打开", Tag = $"pinapp:{app.Id}" };
        open.Click += PinnedApp_Click;
        var remove = new MenuFlyoutItem { Text = "从侧边栏移除", Tag = $"pinapp:{app.Id}" };
        remove.Click += PinnedApp_Remove_Click;
        flyout.Items.Add(open);
        flyout.Items.Add(remove);
        button.ContextFlyout = flyout;

        Grid.SetRow(button, rowOffset + index / cols);
        Grid.SetColumn(button, index % cols);
        ToolStack.Children.Add(button);
        _toolButtons.Add(button);
    }

    private void LoadPinnedIcon(Image image, FontIcon fallback, string path)
    {
        try
        {
            var source = Services.AppIconService.Get(path);
            if (source is null) return;

            image.Source = source;
            image.Visibility = Visibility.Visible;
            fallback.Visibility = Visibility.Collapsed;
        }
        catch
        {
        }
    }

    private void PinnedApp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string tag) return;
        if (!tag.StartsWith("pinapp:", StringComparison.Ordinal)) return;

        var app = PinnedAppLauncher.FindById(tag[7..]);
        if (app is null) return;

        if (PinnedAppLauncher.Launch(app) is { } error)
        {
            ShowPinnedError(element as Button, error);
            return;
        }

        Collapse();
    }

    private void PinnedApp_Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string tag) return;
        if (!tag.StartsWith("pinapp:", StringComparison.Ordinal)) return;
        if (!PinnedAppLauncher.RemoveById(tag[7..])) return;

        ApplyModules();
        App.MainWindow?.RefreshHotkeys();
    }

    private void ShowPinnedError(Button? anchor, string message)
    {
        SuppressAutoCollapse = true;
        ShowConfirmFlyout(anchor, "快捷应用", message, "知道了", () => { },
            onClosed: () => { SuppressAutoCollapse = false; }, dangerStyle: false);
    }

    private static string LabelOf(SidebarModule m)
    {
        if (!App.Settings.Current.SidebarLongLabels) return m.ShortName;
        return m.LongName.Length > 0 ? m.LongName : m.ShortName;
    }

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string id) return;
        try
        {
            var m = SidebarModules.Find(id);
            if (m is null) return;

            
            if (m.Kind == SidebarModuleKinds.Action)
            {
                
                
                
                
                
                
                if (m.Id == "security")
                {
                    ShowSecurityFlyout(b);
                    return;
                }

                if (m.Id == "ppttouch")
                {
                    ShowPptTouchFlyout(b);
                    return;
                }

                
                
                
                var asks = TeachingActions.AsksFirst(m.Id);
                var hint = TeachingActions.Run(m.Id);

                if (hint is { Length: > 0 })
                {
                    
                    
                    SuppressAutoCollapse = true;
                    var lines = hint.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    var title = lines.Length > 0 ? lines[0].Trim() : hint;
                    var body = lines.Length > 1 ? lines[1].Trim() : null;

                    var confirmed = false;

                    
                    
                    ShowConfirmFlyout(b, title, body, asks ? "确定关闭" : "知道了", () =>
                    {
                        if (!asks) return;                 
                        confirmed = true;
                        SuppressAutoCollapse = false;
                        TeachingActions.ConfirmPending(m.Id);
                        Touch();
                    },
                    onClosed: () =>
                    {
                        
                        
                        if (!confirmed) TeachingActions.RefocusPrevious();
                    },
                    dangerStyle: asks);

                    
                    
                }
                else
                {
                    HideConfirmFlyout();
                    Collapse();
                }
                return;
            }

            
            if (m.Kind == SidebarModuleKinds.Panel)
            {
                if (m.Id == "brightness") ToggleBrightness();
                else ToggleVolume();
                return;
            }

            Collapse();                                        
            if (m.Kind == SidebarModuleKinds.Page && m.Page is not null)
                App.MainWindow?.OpenToolSettings(m.Page);      
            else if (m.Kind == SidebarModuleKinds.Window)
                OpenModuleWindow(m);                           
            else
                ToolPaletteWindow.ShowTool(m.Id);              
        }
        catch (Exception ex)
        {
            Log("打开工具失败: " + ex.Message);
        }
    }

    private static void OpenModuleWindow(SidebarModule m)
    {
        // 数据层只存字符串 key；窗口类型由 Views 侧注册表反查（Data 不再依赖 Views）。
        if (SidebarWindowRegistry.TryResolve(m.WindowKey, out var type))
        {
            try
            {
                var show = type.GetMethod(
                    "Show",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                    binder: null, types: Type.EmptyTypes, modifiers: null);

                if (show is not null)
                {
                    show.Invoke(null, null);
                    return;
                }

                
                Log($"模块 {m.Id} 的窗口没有 public static Show()，已退回学科工具窗");
            }
            catch (Exception ex)
            {
                Log($"打开模块 {m.Id} 的窗口失败: {ex.Message}");
                return;
            }
        }

        SubjectToolsWindow.ShowTool(m.WindowTool);
    }

    private void ToggleVolume()
    {
        SuppressAutoCollapse = true;
        VolumeWindow.Toggle(VolumeWindow.Target.Volume, _edge);
    }

    private void ToggleBrightness()
    {
        SuppressAutoCollapse = true;
        VolumeWindow.Toggle(VolumeWindow.Target.Brightness, _edge);
    }

    private static ImageSource? AppIconImage()
    {
        if (_appIconImage is not null) return _appIconImage;
        try
        {
            var path = EmbeddedAssets.ExtractToCache("AppIcon-512.png", "app-icon.png");
            if (string.IsNullOrEmpty(path)) return null;
            var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            bmp.DecodePixelWidth = 64;          
            bmp.UriSource = new Uri(path);
            _appIconImage = bmp;
        }
        catch (Exception ex)
        {
            Log("解应用图标失败: " + ex.Message);
        }
        return _appIconImage;
    }

    private static int VisibleFooterCount()
    {
        var hidden = App.Settings.Current.SidebarFooterHidden ?? Array.Empty<string>();
        return SidebarFooterKeys.All.Count(k => !hidden.Contains(k));
    }
    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        var pinned = !App.Settings.Current.SidebarPinned;
        App.Settings.Current.SidebarPinned = pinned;
        App.Settings.Save();

        _idle.Stop();                       
        UpdatePinVisual();
        Touch();                            
        Log(pinned ? "常驻：开" : "常驻：关");
    }

    private void UpdatePinVisual()
    {
        try
        {
            var pinned = App.Settings.Current.SidebarPinned;
            if (_pinIcon is not null)
            {
                _pinIcon.Glyph = pinned ? "\uE840" : "\uE718";      

                if (pinned)
                {
                    _pinIcon.Foreground = new SolidColorBrush(AccentColor());
                }
                else
                {
                    
                    
                    
                    
                    
                    _pinIcon.ClearValue(FontIcon.ForegroundProperty);
                }
            }

            if (PinButton is not null)
                ToolTipService.SetToolTip(PinButton, pinned
                    ? "常驻中：展开后不会自动收起（再点一下松开）"
                    : "常驻：展开后不自动收起（手动点「收起」还是能收）");
        }
        catch (Exception ex)
        {
            Log("常驻外观更新失败: " + ex.Message);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!IsDual)
        {
            if (IsFreeMode) App.Settings.Current.SidebarFreeEdge = "right";
            else App.Settings.Current.SidebarEdge = "right";
        }

        App.Settings.Current.SidebarPosRatio = -1;
        App.Settings.Save();

        
        ApplySetting();
        Partner()?.SnapToSetting();
        Touch();
    }

    private void Hide_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.Current.SidebarEnabled = false;
        App.Settings.Save();
        HideSidebar();                                    
    }

    private void OpenApp_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            App.MainWindow?.ShowFromTray();
        }
        catch (Exception ex)
        {
            Log("打开主界面失败: " + ex.Message);
        }
    }

}