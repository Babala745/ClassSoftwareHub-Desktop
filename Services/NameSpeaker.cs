using System;
using System.Linq;
using System.Threading.Tasks;
using ClassSoftwareHub.Desktop.Core;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace ClassSoftwareHub.Desktop.Services;

/// <summary>
/// 朗读姓名（P0-08，2026-11-29）：抽号后把抽中的名字读出来。
///
/// 从 AnnounceWindow 的 TTS 逻辑抽出来做成公共服务 —— 那边是"全屏播报正文"，
/// 这边是"抽号页读名字"，两处共用一套中文语音选择 + 单例播放器，避免各写一份。
/// ⚠️ 只有一台设备同时只会有一个朗读在响：新的一次会先停掉上一次。
/// </summary>
public static class NameSpeaker
{
    private static MediaPlayer? _player;
    private static SpeechSynthesisStream? _stream;
    private static SpeechSynthesizer? _synth;

    public static bool HasChineseVoice
        => SpeechSynthesizer.AllVoices.Any(v => v.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase));

    /// <summary>朗读文本。没有中文语音 / 失败时静默跳过（不打断抽号流程）。</summary>
    public static async Task SpeakAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Stop();
        try
        {
            var voice = SpeechSynthesizer.AllVoices
                .FirstOrDefault(v => v.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            if (voice is null)
            {
                AppLog.Warn("tts", "系统没有中文语音，跳过朗读姓名");
                return;
            }

            var synth = new SpeechSynthesizer { Voice = voice };
            var stream = await synth.SynthesizeTextToStreamAsync(text);
            _synth = synth;
            _stream = stream;

            var player = new MediaPlayer();
            player.MediaEnded += (_, _) => Stop();
            player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
            _player = player;
            player.Play();
        }
        catch (Exception ex)
        {
            AppLog.Warn("tts", "朗读姓名失败：" + ex.Message);
            Stop();
        }
    }

    public static void Stop()
    {
        try { _player?.Pause(); } catch { }
        try { _player?.Dispose(); } catch { }
        try { _stream?.Dispose(); } catch { }
        try { _synth?.Dispose(); } catch { }
        _player = null;
        _stream = null;
        _synth = null;
    }
}
