using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;

namespace ClassSoftwareHub.Desktop.Services;

/// <summary>一条命令的执行结果。</summary>
public sealed class ApiResult
{
    public bool Ok { get; init; }
    public string? Message { get; init; }
    public object? Data { get; init; }
}

/// <summary>
/// API 命令总线：软件能做的每一件事，这里都挂一个名字。
///
/// <para>设计要点：<b>动作类的调用全部走反射</b>，这样软件更新后即便某些类型改名/搬家，
/// 命令表依然能自动发现可用目标，不会整片编译失败 —— 只是那个动作暂时不可用而已。</para>
/// </summary>
public static class ApiCommands
{
    /// <summary>命令表：名字 → 处理函数。</summary>
    private static readonly Dictionary<string, Func<Dictionary<string, string>, Task<ApiResult>>> Commands =
        new(StringComparer.OrdinalIgnoreCase);

    static ApiCommands()
    {
        // ── 基础 ──
        Register("ping", _ => Task.FromResult(Ok("pong")));
        Register("version", _ => Task.FromResult(Ok(new
        {
            app = Core.ShellConfig.AppName,
            version = Core.ShellConfig.ShellVersion,
            display = Core.ShellConfig.DisplayVersion,
            channel = Core.ShellConfig.DefaultUpdateChannel,
            pid = Environment.ProcessId,
        })));
        Register("status", _ => Task.FromResult(Ok(new
        {
            api = LocalApiServer.IsRunning,
            sidebarVisible = Views.ToolSidebarWindow.IsSidebarVisible,
            sidebarEdge = Views.ToolSidebarWindow.CurrentEdge,
            mainWindow = App.MainWindow is not null,
            installed = App.Settings.Current is not null,
        })));

        // ── 主窗口 ──
        Register("show-window", async _ => await RunOnUiAsync(() =>
        {
            App.MainWindow?.ShowFromTray();
            return Ok("主窗口已叫出");
        }));
        Register("open-settings", async a => await RunOnUiAsync(() =>
        {
            var section = Arg(a, "section");
            var page = Arg(a, "page");
            if (!string.IsNullOrWhiteSpace(page))
            {
                var t = FindType(page);
                if (t is null) return Fail($"找不到页面类型：{page}");
                App.MainWindow?.OpenToolSettings(t);
                return Ok($"已打开设置页 {page}");
            }
            App.MainWindow?.ShowFromTray();
            App.MainWindow?.Shell?.NavigateToSettings(section);
            return Ok($"已打开设置{section}");
        }));
        Register("navigate", async a => await RunOnUiAsync(() =>
        {
            var tag = Arg(a, "tag");
            if (string.IsNullOrWhiteSpace(tag)) return Fail("缺少 tag");
            var win = App.MainWindow;
            if (win is null) return Fail("主窗口还不存在");
            var shell = win.Shell;
            if (shell is null) return Fail("主窗口外壳还不存在");
            win.ShowFromTray();
            shell.NavigateTo(tag);
            return Ok($"已导航到 {tag}");
        }));
        Register("open-tool", async a => await RunOnUiAsync(() =>
        {
            var id = Arg(a, "id");
            if (string.IsNullOrWhiteSpace(id)) return Fail("缺少 id");
            var t = FindToolType(id);
            if (t is null) return Fail($"找不到工具：{id}");
            App.MainWindow?.OpenToolSettings(t);
            return Ok($"已打开工具 {id}");
        }));
        Register("palette", async a => await RunOnUiAsync(() =>
        {
            Views.ToolPaletteWindow.ShowTool(Arg(a, "tool"));
            return Ok("已打开工具面板");
        }));
        Register("open-external", async a => await RunOnUiAsync(() =>
        {
            var url = Arg(a, "url");
            if (string.IsNullOrWhiteSpace(url)) return Fail("缺少 url");
            App.MainWindow?.OpenExternal(url);
            return Ok($"已打开 {url}");
        }));

        // ── 右侧边条 ──
        Register("sidebar-expand", async _ => await RunOnUiAsync(() =>
        {
            Views.ToolSidebarWindow.ExpandForAutomation();
            return Ok("边条已展开");
        }));
        Register("sidebar-collapse", async _ => await RunOnUiAsync(() =>
        {
            Views.ToolSidebarWindow.CollapseForAutomation();
            return Ok("边条已收起");
        }));
        Register("sidebar-toggle", async _ => await RunOnUiAsync(() =>
        {
            Views.ToolSidebarWindow.ToggleForAutomation();
            return Ok("边条状态已切换");
        }));
        Register("sidebar-show", async _ => await RunOnUiAsync(() =>
        {
            Views.ToolSidebarWindow.ShowSidebar();
            return Ok("边条已显示");
        }));
        Register("sidebar-hide", async _ => await RunOnUiAsync(() =>
        {
            Views.ToolSidebarWindow.HideSidebar();
            return Ok("边条已隐藏");
        }));
        Register("sidebar-modules", async _ => await RunOnUiAsync(() =>
        {
            Views.ToolSidebarWindow.ApplyModules();
            return Ok("边条模块已重建");
        }));
        Register("sidebar-notify", async a => await RunOnUiAsync(() =>
        {
            var title = Arg(a, "title") ?? "通知";
            var body = Arg(a, "body") ?? "";
            // 作者版边条没有 NotifyAll；用系统通知 + 日志代替。
            ShowSystemNotification(title, body);
            Core.AppLog.Info("api", $"边条通知：{title} / {body}");
            return Ok("已发出通知");
        }));

        // ── 模块与动作（反射调用，源码变动后依然能发现）──
        Register("module", async a => await RunOnUiAsync(() =>
        {
            var id = Arg(a, "id");
            if (string.IsNullOrWhiteSpace(id)) return Fail("缺少 id");
            var m = FindSidebarModule(id);
            if (m is null) return Fail($"找不到模块：{id}");
            // security / ppttouch 是侧边栏弹出菜单专用动作，API 无头调用弹不出菜单。
            // 明确拒绝，别让它假成功（与 action 命令保持一致）。
            if (TeachingActions.IsSidebarFlyoutOnly(id))
                return Fail($"模块「{id}」只能在侧边栏点击菜单触发，API 不支持");
            InvokeSidebarModule(m);
            return Ok($"已触发模块 {id}");
        }));
        Register("action", async a => await RunOnUiAsync(() =>
        {
            var id = Arg(a, "id");
            if (string.IsNullOrWhiteSpace(id)) return Fail("缺少 id");
            // 这两个是侧边栏弹出菜单专用动作，API 无头调用弹不出菜单。
            // 明确拒绝，别让它落到 TeachingActions.Begin 的 default 里假成功。
            if (TeachingActions.IsSidebarFlyoutOnly(id))
                return Fail($"动作「{id}」只能在侧边栏点击菜单触发，API 不支持");
            var hint = TeachingActions.Run(id);
            string? hintText = hint is { Length: > 0 } ? hint : null;
            return Ok(new { id, hint = hintText });
        }));
        Register("list-modules", _ => Task.FromResult(Ok(
            FindAllSidebarModules().Select(m => new
            {
                id = Prop(m, "Id"),
                name = Prop(m, "ShortName"),
                kind = Prop(m, "Kind"),
            }).ToArray())));
        Register("list-actions", _ => Task.FromResult(Ok(
            FindAllActionIds().ToArray())));

        // ── 设置读写 ──
        Register("get-settings", _ => Task.FromResult(Ok(ReadSettings())));
        Register("set-setting", async a => await RunOnUiAsync(() =>
        {
            var key = Arg(a, "key");
            var value = Arg(a, "value");
            if (string.IsNullOrWhiteSpace(key)) return Fail("缺少 key");

            // ⛔ 改之前先拍个快照：改完要靠它对比出"哪些副作用该打"，
            //    否则 API 改设置会像没改一样（界面纹丝不动，要重启才生效）。
            var before = App.Settings.Snapshot();
            if (!TrySetSetting(key, value!, out var err)) return Fail(err!);
            App.Settings.Save();
            SettingsApplier.ApplyChanged(before, App.Settings.Current);
            return Ok(new { key, value });
        }));

        // ── 通知与杂项 ──
        Register("notify", async a => await RunOnUiAsync(() =>
        {
            var title = Arg(a, "title") ?? "ClassSoftwareHub";
            var body = Arg(a, "body") ?? "";
            ShowSystemNotification(title, body);
            Core.AppLog.Info("api", $"通知：{title} / {body}");
            return Ok("已弹通知");
        }));
        Register("log", a =>
        {
            var msg = Arg(a, "message") ?? "";
            Core.AppLog.Info("api", msg);
            return Task.FromResult(Ok("已记日志"));
        });
    }

    // ── 注册与调用 ────────────────────────────────────────────

    private static void Register(string name, Func<Dictionary<string, string>, Task<ApiResult>> handler)
        => Commands[name] = handler;

    /// <summary>列出所有命令（给 /api/capabilities 用）。</summary>
    public static object[] Describe() => Commands.Keys.OrderBy(k => k).ToArray();

    /// <summary>执行一条命令。</summary>
    public static Task<ApiResult> InvokeAsync(string cmd, Dictionary<string, string> args)
    {
        try
        {
            if (!Commands.TryGetValue(cmd, out var handler))
                return Task.FromResult(Fail($"未知命令：{cmd}（用 /api/capabilities 看清单）"));

            return handler(args);
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("api", ex, "执行命令 " + cmd);
            return Task.FromResult(Fail(ex.Message));
        }
    }

    /// <summary>发一条 Windows 系统通知（失败不抛，只是没弹出来）。</summary>
    private static void ShowSystemNotification(string title, string body)
    {
        try
        {
            var manager = Microsoft.Windows.AppNotifications.AppNotificationManager.Default;
            manager.Register();
            var note = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                .AddText(title)
                .AddText(body)
                .BuildNotification();
            manager.Show(note);
        }
        catch (Exception ex)
        {
            Core.AppLog.Warn("api", "发系统通知失败：" + ex.Message);
        }
    }

    private static ApiResult Ok(object? data = null) => new() { Ok = true, Data = data };
    private static ApiResult Fail(string msg) => new() { Ok = false, Message = msg };

    private static string? Arg(Dictionary<string, string> a, string key)
        => a.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;

    // ── UI 线程调度 ──────────────────────────────────────────

    /// <summary>UI 线程执行。WinUI 的控件只能在 UI 线程碰。</summary>
    private static Task<ApiResult> RunOnUiAsync(Func<ApiResult> action)
    {
        try
        {
            // ⛔ 必须拿主窗口的 DispatcherQueue：GetForCurrentThread() 在后台线程恒为 null，
            //    拿不到就等于"在后台线程直接碰 UI 元素" → 跨线程异常 → 调用方只看到 400。
            var q = App.MainWindow?.DispatcherQueue;
            if (q is null)
            {
                Core.AppLog.Warn("api", "拿不到主窗口的 DispatcherQueue，命令直接执行（可能跨线程失败）");
                return Task.FromResult(action());
            }

            // 已经就在 UI 线程上就别绕一圈（绕了会死锁）。
            if (q.HasThreadAccess) return Task.FromResult(action());

            // ⛔ 用 TaskCompletionSource + await，绝不 .Wait()/.Result：
            //    官方明确「UI 线程绝不能阻塞等待 UI 线程」，同步等会死锁。
            var tcs = new TaskCompletionSource<ApiResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!q.TryEnqueue(() =>
            {
                try { tcs.TrySetResult(action()); }
                catch (Exception ex) { tcs.TrySetResult(Fail(ex.Message)); }
            }))
            {
                return Task.FromResult(Fail("无法投递到 UI 线程"));
            }
            return tcs.Task;
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("api", ex, "在 UI 线程执行命令");
            return Task.FromResult(Fail(ex.Message));
        }
    }

    // ── 反射工具（源码更新后仍能工作）────────────────────────

    /// <summary>
    /// 安全地列出程序集里的所有类型。
    ///
    /// <para>⚠️ 为什么不能直接 <c>asm.GetTypes()</c>：那个方法要求**每个**类型都能加载成功，
    /// 只要程序集里有**一个**类型加载不了（缺依赖、版本对不上、某个可选组件没装），
    /// 整个调用就抛 <see cref="ReflectionTypeLoadException"/> —— 命令总线直接崩，
    /// 连"这个命令找不到"这种正常情况都返回不了。</para>
    ///
    /// <para>所以这里兜住：能加载的类型照常返回，加载不了的那部分从
    /// <see cref="ReflectionTypeLoadException.Types"/> 里挑出非 null 的凑合用；
    /// 实在拿不到就返回空表 —— 少认几个类型，远好过整个总线崩掉。</para>
    /// </summary>
    private static IReadOnlyList<Type> SafeGetTypes(Assembly asm)
    {
        try
        {
            return asm.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            // ex.Types 里加载失败的位是 null，要滤掉
            var loaded = ex.Types?.Where(x => x is not null).Select(x => x!).ToArray()
                        ?? Array.Empty<Type>();
            Core.AppLog.Warn("api",
                $"枚举 {asm.GetName().Name} 的类型时有 {ex.Types?.Length - loaded.Length} 个加载失败，已跳过");
            return loaded;
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("api", ex, $"枚举程序集 {asm.GetName().Name} 的类型");
            return Array.Empty<Type>();
        }
    }

    private static Type? FindType(string name)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? t = null;
            try
            {
                t = asm.GetType(name);
            }
            catch (Exception ex)
            {
                // 找不到就当没有，别让一次失败的查找把整个命令总线带崩
                Core.AppLog.Exception("api", ex, $"查找类型 {name}");
                continue;
            }

            if (t is not null) return t;

            // 简名匹配：只给类型名（不含命名空间）
            t = SafeGetTypes(asm).FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (t is not null) return t;
        }
        return null;
    }

    private static Type? FindToolType(string id)
    {
        // 工具页命名规律：Pages.Tools.*ToolPage / Pages.*Page
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = SafeGetTypes(asm).FirstOrDefault(x =>
                x.Name.Equals(id, StringComparison.OrdinalIgnoreCase)
                || x.Name.Equals(id + "Page", StringComparison.OrdinalIgnoreCase)
                || x.Name.Equals(id + "ToolPage", StringComparison.OrdinalIgnoreCase));
            if (t is not null && typeof(FrameworkElement).IsAssignableFrom(t)) return t;
        }
        return null;
    }

    private static object? FindSidebarModule(string id)
    {
        var t = FindType("ClassSoftwareHub.Desktop.Data.SidebarModules");
        var find = t?.GetMethod("Find", BindingFlags.Public | BindingFlags.Static);
        return find?.Invoke(null, new object?[] { id });
    }

    private static IEnumerable<object> FindAllSidebarModules()
    {
        try
        {
            var t = FindType("ClassSoftwareHub.Desktop.Data.SidebarModules");
            var all = t?.GetProperty("All", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (all is System.Collections.IEnumerable e) return e.Cast<object>();
            return Array.Empty<object>();
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("api", ex, "枚举侧边栏模块");
            return Array.Empty<object>();
        }
    }

    /// <summary>反射取一个属性值（拿不到就返回 null）。</summary>
    private static string? Prop(object o, string name)
        => o?.GetType().GetProperty(name)?.GetValue(o) as string;

    private static IEnumerable<string> FindAllActionIds()
    {
        var ids = new List<string>();
        try
        {
            var t = FindType("ClassSoftwareHub.Desktop.Data.SidebarModules");
            var all = t?.GetProperty("All", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (all is System.Collections.IEnumerable e)
            {
                foreach (var m in e)
                {
                    var kind = Prop(m!, "Kind");
                    if (kind == "action")
                    {
                        var id = Prop(m!, "Id");
                        if (!string.IsNullOrEmpty(id)) ids.Add(id);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("api", ex, "枚举动作 ID");
        }
        return ids;
    }

    /// <summary>触发一个侧边栏模块（用反射调它的 Show/Action）。</summary>
    private static void InvokeSidebarModule(object module)
    {
        var mt = module.GetType();
        var id = mt.GetProperty("Id")?.GetValue(module) as string ?? "";
        var kind = mt.GetProperty("Kind")?.GetValue(module) as string ?? "";

        // Action 类：走 TeachingActions
        if (kind == "action")
        {
            var r = TeachingActions.Run(id);
            if (r is { Length: > 0 })
                Core.AppLog.Info("api", "动作返回提示：" + r);
            return;
        }

        // 其余类：找模块自己的 public static Show(...) 或 public void Show()
        var show = mt.GetMethod("Show", BindingFlags.Public | BindingFlags.Static);
        if (show is not null)
        {
            var ps = show.GetParameters();
            var argv = ps.Length == 0 ? Array.Empty<object?>() : new object?[] { null };
            show.Invoke(null, argv);
            return;
        }

        // 兜底：当作工具 id 打开调色板
        Views.ToolPaletteWindow.ShowTool(id);
    }

    // ── 设置读写 ──────────────────────────────────────────────

    private static Dictionary<string, string?> ReadSettings()
    {
        var map = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var s = App.Settings.Current;
        if (s is null) return map;

        foreach (var p in s.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead) continue;
            // 只暴露简单类型，复杂对象（列表/字典）跳过，避免 JSON 序列化炸掉
            var t = p.PropertyType;
            if (t != typeof(string) && t != typeof(bool) && t != typeof(int) && t != typeof(long)
                && t != typeof(double) && t != typeof(float) && !t.IsEnum) continue;
            try
            {
                var v = p.GetValue(s);
                map[p.Name] = v is null ? null : (v is Enum en ? en.ToString() : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture));
            }
            catch { }
        }
        return map;
    }


    private static bool TrySetSetting(string key, string value, out string? error)
    {
        error = null;
        var s = App.Settings.Current;
        if (s is null) { error = "设置尚未加载"; return false; }

        var p = s.GetType().GetProperty(key, BindingFlags.Public | BindingFlags.Instance);
        if (p is null || !p.CanWrite) { error = $"没有可写的设置项：{key}"; return false; }

        try
        {
            var t = p.PropertyType;
            object? v;
            if (t.IsEnum) v = Enum.Parse(t, value, ignoreCase: true);
            else if (t == typeof(bool)) v = value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1";
            else if (t == typeof(int)) v = int.Parse(value);
            else if (t == typeof(long)) v = long.Parse(value);
            else if (t == typeof(double)) v = double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            else if (t == typeof(float)) v = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            else v = value;

            p.SetValue(s, v);
            return true;
        }
        catch (Exception ex)
        {
            error = $"设置 {key}={value} 失败：{ex.Message}";
            return false;
        }
    }
}
