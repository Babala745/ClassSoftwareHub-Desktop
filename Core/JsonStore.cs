using System;
using System.IO;
using System.Text.Json;

namespace ClassSoftwareHub.Desktop.Core;

/// <summary>
/// 小型 JSON 存档的统一读写（%LOCALAPPDATA%\ClassSoftwareHub\*.json）。
///
/// <para>⛔ 存档文件的键名是**用户数据格式**，不能改名；本类只管读写方式，不碰内容。</para>
/// <para>为什么统一：原先 8 处各写一份「拼路径 → 反序列化 → 吞异常」，已经分叉出
/// 「原子写」和「非原子写」两种行为（写一半断电会留坏文件）。</para>
/// </summary>
public static class JsonStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>存档目录（%LOCALAPPDATA%\ClassSoftwareHub）。</summary>
    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ShellConfig.AppName);

    /// <summary>存档文件完整路径。</summary>
    public static string PathOf(string fileName) => Path.Combine(DataDir, fileName);

    /// <summary>
    /// 读一个存档。文件不存在、读不了、内容坏了都返回 <paramref name="fallback"/>。
    /// </summary>
    public static T Load<T>(string fileName, Func<T> fallback) => Load(fileName, fallback, Options);

    /// <summary>读一个存档（自定义序列化选项）。</summary>
    public static T Load<T>(string fileName, Func<T> fallback, JsonSerializerOptions options)
    {
        try
        {
            var path = PathOf(fileName);
            if (!File.Exists(path)) return fallback();

            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return fallback();

            return JsonSerializer.Deserialize<T>(text, options) ?? fallback();
        }
        catch (Exception ex)
        {
            // P2-34 Fail-Closed：JSON 解析 / 读取失败时，先把损坏的原文件留一份
            // .corrupt 备份，再返回默认值。否则下次 Save 会用空默认值覆盖掉它，
            // 课堂名单等数据就永久丢了（异常断电后的真实事故场景）。
            TryPreserveCorrupt(fileName);
            AppLog.Warn("store", $"读取 {fileName} 失败，用默认值（原文件已另存 .corrupt）：{ex.Message}");
            return fallback();
        }
    }

    /// <summary>把损坏的存档另存为 .corrupt（带时间戳，不覆盖旧的备份）。失败不影响主流程。</summary>
    private static void TryPreserveCorrupt(string fileName)
    {
        try
        {
            var path = PathOf(fileName);
            if (!File.Exists(path)) return;
            var backup = $"{path}.corrupt.{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(path, backup, overwrite: false);
            AppLog.Warn("store", $"损坏存档已备份：{backup}");
        }
        catch (Exception ex)
        {
            AppLog.Warn("store", $"备份损坏存档失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 写一个存档（**原子写**：先写临时文件再替换，断电不会留半截文件）。
    /// ⚠️ 存档里有课堂名单等个人信息，别往公开网盘同步。
    /// </summary>
    public static bool Save<T>(string fileName, T value) => Save(fileName, value, Options);

    /// <summary>写一个存档（自定义序列化选项）。</summary>
    public static bool Save<T>(string fileName, T value, JsonSerializerOptions options)
    {
        try
        {
            var path = PathOf(fileName);
            Directory.CreateDirectory(DataDir);

            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, options));
            // ⚠️ 留一份 .bak：原子写能防"半截文件"，但防不了"写进了错误的值"。
            //    原来的 File.Replace 会顺手留 .bak（SettingsStore 就是这么做的）。
            if (File.Exists(path))
                File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(tmp, path);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("store", $"写入 {fileName} 失败：{ex.Message}");
            return false;
        }
    }
}
