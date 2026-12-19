using System.IO;
using System.Reflection;

namespace TwitchSillyRewards.Platform;

public static class LinuxAudioBackend
{
    public static async Task PlayAudioFileAsync(string filePath, int volumePercent, CancellationToken ct)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Sound file not found: {filePath}");
        }

        int vol = Math.Clamp(volumePercent, 0, 100);

        if (PlatformHelper.IsCommandAvailable("ffplay"))
        {
            await PlatformHelper.RunCommandAsync(
                "ffplay",
                ["-nodisp", "-autoexit", "-loglevel", "quiet", "-volume", vol.ToString(), filePath],
                ct);
            return;
        }

        if (PlatformHelper.IsCommandAvailable("mpv"))
        {
            await PlatformHelper.RunCommandAsync(
                "mpv",
                ["--no-video", "--really-quiet", $"--volume={vol}", filePath],
                ct);
            return;
        }

        if (PlatformHelper.IsCommandAvailable("pw-play"))
        {
            double pwVol = vol / 100.0;
            await PlatformHelper.RunCommandAsync(
                "pw-play",
                ["--volume", pwVol.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), filePath],
                ct);
            return;
        }

        if (PlatformHelper.IsCommandAvailable("paplay"))
        {
            await PlatformHelper.RunCommandAsync("paplay", [filePath], ct);
            return;
        }

        throw new InvalidOperationException("No supported Linux audio player found (install ffmpeg, mpv, or pipewire/pulseaudio-utils).");
    }

    public static async Task PlayEmbeddedFlashbangAsync(float volume, CancellationToken ct)
    {
        using var resourceStream = typeof(LinuxAudioBackend).Assembly
            .GetManifestResourceStream("TwitchSillyRewards.Assets.flashbang.mp3");
        if (resourceStream == null)
        {
            return;
        }

        var tempFile = Path.Combine(Path.GetTempPath(), $"tsr_flashbang_{Guid.NewGuid():N}.mp3");
        try
        {
            await using (var fs = File.Create(tempFile))
            {
                await resourceStream.CopyToAsync(fs, ct);
            }

            int volPercent = Math.Clamp((int)Math.Round(volume * 100f), 0, 100);
            await PlayAudioFileAsync(tempFile, volPercent, ct);
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
            catch { }
        }
    }

    public static async Task SpeakTtsAsync(string text, int volumePercent, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        int vol = Math.Clamp(volumePercent, 0, 100);

        if (PlatformHelper.IsCommandAvailable("espeak-ng"))
        {
            int amp = Math.Clamp(vol * 2, 0, 200);
            await PlatformHelper.RunCommandAsync("espeak-ng", ["-a", amp.ToString(), text], ct);
            return;
        }

        if (PlatformHelper.IsCommandAvailable("espeak"))
        {
            int amp = Math.Clamp(vol * 2, 0, 200);
            await PlatformHelper.RunCommandAsync("espeak", ["-a", amp.ToString(), text], ct);
            return;
        }

        if (PlatformHelper.IsCommandAvailable("spd-say"))
        {
            await PlatformHelper.RunCommandAsync("spd-say", ["-w", text], ct);
            return;
        }

        if (PlatformHelper.IsCommandAvailable("flite"))
        {
            await PlatformHelper.RunCommandAsync("flite", ["-t", text], ct);
            return;
        }

        throw new InvalidOperationException("No Linux TTS engine found (install espeak-ng, espeak, or speech-dispatcher).");
    }

    public static async Task MuteSystemAsync(int durationSeconds, CancellationToken ct)
    {
        if (PlatformHelper.IsCommandAvailable("wpctl"))
        {
            var (_, beforeOut, _) = await PlatformHelper.RunCommandAsync("wpctl", ["get-volume", "@DEFAULT_AUDIO_SINK@"], ct);
            bool wasMuted = beforeOut.Contains("[MUTED]", StringComparison.OrdinalIgnoreCase);

            await PlatformHelper.RunCommandAsync("wpctl", ["set-mute", "@DEFAULT_AUDIO_SINK@", "1"], ct);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(durationSeconds), ct);
            }
            finally
            {
                await PlatformHelper.RunCommandAsync("wpctl", ["set-mute", "@DEFAULT_AUDIO_SINK@", wasMuted ? "1" : "0"], CancellationToken.None);
            }
            return;
        }

        if (PlatformHelper.IsCommandAvailable("pactl"))
        {
            var (_, beforeOut, _) = await PlatformHelper.RunCommandAsync("pactl", ["get-sink-mute", "@DEFAULT_SINK@"], ct);
            bool wasMuted = beforeOut.Contains("yes", StringComparison.OrdinalIgnoreCase);

            await PlatformHelper.RunCommandAsync("pactl", ["set-sink-mute", "@DEFAULT_SINK@", "1"], ct);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(durationSeconds), ct);
            }
            finally
            {
                await PlatformHelper.RunCommandAsync("pactl", ["set-sink-mute", "@DEFAULT_SINK@", wasMuted ? "1" : "0"], CancellationToken.None);
            }
            return;
        }

        if (PlatformHelper.IsCommandAvailable("amixer"))
        {
            await PlatformHelper.RunCommandAsync("amixer", ["set", "Master", "mute"], ct);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(durationSeconds), ct);
            }
            finally
            {
                await PlatformHelper.RunCommandAsync("amixer", ["set", "Master", "unmute"], CancellationToken.None);
            }
            return;
        }

        throw new InvalidOperationException("No supported Linux audio mixer found (wpctl, pactl, or amixer).");
    }
}
