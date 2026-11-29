using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClassSoftwareHub.Desktop.Services;

/// <summary>
/// 本地 HTTP API 服务：让外部脚本/自动化工具控制这个软件。
///
/// <para>安全边界（别改）：</para>
/// <list type="bullet">
///   <item><description>只绑 <c>127.0.0.1</c>，绝不绑 <c>0.0.0.0</c> —— 局域网里的机器够不着。</description></item>
///   <item><description>每次启动生成随机 token，写进 <c>%LOCALAPPDATA%\ClassSoftwareHub\api-token.txt</c>；
///     没有 token 的请求一律 401。</description></item>
///   <item><description>拒绝带 <c>Origin</c> 头的请求：浏览器里的网页能访问 127.0.0.1，
///     没有这条，一个恶意网页就能拿本机的 token 来调本机。</description></item>
/// </list>
///
/// <para>用法：<c>GET /api/ping</c>、<c>POST /api/cmd</c>（JSON）、
/// <c>GET /api/capabilities</c>（列出所有可调用的命令）。</para>
/// </summary>
public static class LocalApiServer
{
    /// <summary>监听端口（127.0.0.1:17821）。</summary>
    public const int Port = 17821;

    /// <summary>token 文件路径。</summary>
    public static string TokenPath => Path.Combine(Core.AppPaths.DataDir, "api-token.txt");

    private static HttpListener? _listener;
    private static CancellationTokenSource? _cts;
    private static string _token = "";

    /// <summary>当前实例的 token（没有服务时为空）。</summary>
    public static string CurrentToken => _token;

    /// <summary>服务是否在跑。</summary>
    public static bool IsRunning => _listener?.IsListening == true;

    /// <summary>启动服务。失败不抛（不影响软件正常启动）。</summary>
    public static bool Start()
    {
        if (IsRunning) return true;

        try
        {
            _token = NewToken();
            WriteTokenFile(_token);

            var listener = new HttpListener();
            // ⛔ 必须是 127.0.0.1，不要换成 "+" 或 "0.0.0.0"（那会把本机变成公网可调的接口）。
            listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            listener.Start();

            _listener = listener;
            _cts = new CancellationTokenSource();

            _ = Task.Run(() => ServeLoop(listener, _cts.Token));

            Core.AppLog.Info("api", $"本地 API 服务已启动 http://127.0.0.1:{Port}/ （token 已写入 {TokenPath}）");
            return true;
        }
        catch (Exception ex)
        {
            Core.AppLog.Exception("api", ex, "启动本地 API 服务");
            return false;
        }
    }

    /// <summary>停服务。</summary>
    public static void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
        _cts = null;
    }

    private static async Task ServeLoop(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
            catch { break; }

            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private static async Task HandleAsync(HttpListenerContext ctx)
    {
        try
        {
            var req = ctx.Request;
            var res = ctx.Response;

            // ① 浏览器发来的跨站请求一律拒：网页能访问 127.0.0.1，带 Origin 的多半是网页。
            var origin = req.Headers["Origin"];
            if (!string.IsNullOrWhiteSpace(origin))
            {
                WriteJson(res, 403, new { error = "forbidden", message = "不接受带 Origin 的请求（防止网页跨站调用本机接口）" });
                return;
            }

            // ② 令牌校验
            if (!IsAuthorized(req))
            {
                WriteJson(res, 401, new { error = "unauthorized", message = "缺少或错误的 token，见 api-token.txt" });
                return;
            }

            var path = (req.Url?.AbsolutePath ?? "/").TrimEnd('/');
            if (path.Length == 0) path = "/";

            if (path == "/api/ping" || path == "/api")
            {
                WriteJson(res, 200, new { ok = true, app = Core.ShellConfig.AppName, version = Core.ShellConfig.ShellVersion, pid = Environment.ProcessId });
                return;
            }

            if (path == "/api/capabilities")
            {
                WriteJson(res, 200, new { ok = true, commands = ApiCommands.Describe() });
                return;
            }

            if (path == "/api/cmd")
            {
                string body;
                using (var sr = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                    body = sr.ReadToEnd();

                // cmd 可以放查询串，也可以放 body 里的 "cmd" 字段（body 里还可以带 "args"）。
                string cmd = req.QueryString["cmd"] ?? "";
                var args = ParseArgs(body);
                if (string.IsNullOrWhiteSpace(cmd) && args.TryGetValue("cmd", out var cmdInBody))
                {
                    cmd = cmdInBody;
                    args.Remove("cmd");
                }
                // body 里的 "args" 可以是对象，也可以是 "k=v,k=v" 的字符串
                if (args.TryGetValue("args", out var rawArgs))
                {
                    args.Remove("args");
                    foreach (var kv in ParseArgs(rawArgs)) args[kv.Key] = kv.Value;
                }


                if (string.IsNullOrWhiteSpace(cmd))
                {
                    WriteJson(res, 400, new { error = "bad_request", message = "缺少 cmd 参数" });
                    return;
                }
                Core.AppLog.Info("api", $"收到命令 {cmd}，参数键：{string.Join(",", args.Keys)}");

                // ⛔ 别同步等：InvokeAsync 内部会把命令投递到 UI 线程，
                //    在这里 .GetResult() 阻塞会把 API 线程占死，且 UI 忙时会超时。
                var result = await ApiCommands.InvokeAsync(cmd, args).ConfigureAwait(false);
                WriteJson(res, result.Ok ? 200 : 400, new
                {
                    ok = result.Ok,
                    message = result.Message,
                    data = result.Data,
                });
                return;
            }

            WriteJson(res, 404, new { error = "not_found", message = "未知路径：" + path });
        }
        catch (Exception ex)
        {
            try { WriteJson(ctx.Response, 500, new { error = "internal", message = ex.Message }); } catch { }
        }
    }

    private static bool IsAuthorized(HttpListenerRequest req)
    {
        if (string.IsNullOrEmpty(_token)) return false;

        // ① Authorization: Bearer <token>
        var auth = req.Headers["Authorization"];
        if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var t = auth["Bearer ".Length..].Trim();
            if (FixedTimeEquals(t, _token)) return true;
        }

        // ② X-CSH-Api-Token 头
        var hdr = req.Headers["X-CSH-Api-Token"];
        if (!string.IsNullOrWhiteSpace(hdr) && FixedTimeEquals(hdr.Trim(), _token)) return true;

        // ③ 查询参数（给 curl 用）
        var q = req.QueryString["token"];
        if (!string.IsNullOrWhiteSpace(q) && FixedTimeEquals(q.Trim(), _token)) return true;

        return false;
    }

    /// <summary>定长比较，避免按字节提前返回泄露前缀。</summary>
    private static bool FixedTimeEquals(string a, string b)
    {
        if (a.Length != b.Length) return false;
        var diff = 0;
        for (var i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    private static Dictionary<string, string> ParseArgs(string body)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(body)) return map;

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return map;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.Object)
                {
                    Flatten(p.Value, map);   // 嵌套对象平铺到同一层
                    continue;
                }
                map[p.Name] = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString() ?? "",
                    JsonValueKind.Number => p.Value.GetRawText(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.Null => "",
                    // 对象/数组：递归展开一层，让 {"args":{"tag":"apps"}} 这种写法能用
                    JsonValueKind.Array => p.Value.GetRawText(),
                    _ => p.Value.GetRawText(),
                };
            }
        }
        catch
        {
            // 不是 JSON 就当成 "k=v,k=v" 的查询串
            foreach (var part in body.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2) map[kv[0].Trim()] = kv[1].Trim();
            }
        }
        return map;
    }

    /// <summary>把嵌套对象的字段平铺到同一层（只处理一层，够用了）。</summary>
    private static void Flatten(JsonElement obj, Dictionary<string, string> map)
    {
        foreach (var p in obj.EnumerateObject())
        {
            map[p.Name] = p.Value.ValueKind switch
            {
                JsonValueKind.String => p.Value.GetString() ?? "",
                JsonValueKind.Number => p.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null => "",
                _ => p.Value.GetRawText(),
            };
        }
    }

    private static void WriteJson(HttpListenerResponse res, int status, object payload)
    {
        try
        {
            var json = JsonSerializer.Serialize(payload);
            var bytes = Encoding.UTF8.GetBytes(json);
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            res.ContentLength64 = bytes.Length;
            res.OutputStream.Write(bytes, 0, bytes.Length);
        }
        catch (Exception ex)
        {
            // ⛔ 别静默吞掉：不然调用方只看到"400 + 空 body"，根本不知道哪错了。
            Core.AppLog.Exception("api", ex, "写响应");
            try
            {
                var err = Encoding.UTF8.GetBytes("{\"ok\":false,\"message\":\"序列化失败: " + ex.Message.Replace("\"", "'") + "\"}");
                res.StatusCode = 500;
                res.ContentType = "application/json; charset=utf-8";
                res.ContentLength64 = err.Length;
                res.OutputStream.Write(err, 0, err.Length);
            }
            catch { }
        }
        finally { try { res.Close(); } catch { } }
    }

    private static string NewToken()
    {
        var bytes = new byte[32];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private static void WriteTokenFile(string token)
    {
        try
        {
            Directory.CreateDirectory(Core.AppPaths.DataDir);
            File.WriteAllText(TokenPath, token, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.AppLog.Warn("api", "写 token 文件失败：" + ex.Message);
        }
    }
}
