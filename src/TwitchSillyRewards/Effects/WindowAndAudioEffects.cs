using System.IO;
#if WINDOWS
using System.Speech.Synthesis;
using NAudio.CoreAudioApi;
using NAudio.Wave;
#endif
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Platform;

namespace TwitchSillyRewards.Effects;

public sealed class WindowDisruptEffect : IEffectExecutor
{
    public string EffectId => EffectIds.WindowDisrupt;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        int repeats = Math.Clamp(context.Item.Effect.RepeatCount, 1, 5);
        for (int i = 0; i < repeats; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            if (context.Item.Parsed.WindowMode == WindowDisruptMode.AltTab)
            {
#if WINDOWS
                NativeInterop.SendAltTab();
#else
                if (!await LinuxKeyInjector.SendAltTabAsync(context.CancellationToken))
                {
                    context.LogInfo("Alt+Tab failed on Linux (requires X11 EWMH/XTest or xdotool).");
                }
#endif
            }
            else
            {
#if WINDOWS
                var hwnd = NativeInterop.GetForegroundWindow();
                if (hwnd != 0)
                {
                    NativeInterop.ShowWindow(hwnd, NativeInterop.SW_MINIMIZE);
                }
#else
                if (!await LinuxKeyInjector.MinimizeActiveWindowAsync(context.CancellationToken))
                {
                    context.LogInfo("Minimize failed on Linux (requires X11 ICCCM/EWMH or xdotool).");
                }
#endif
            }

            if (i + 1 < repeats)
            {
                await Task.Delay(750, context.CancellationToken);
            }
        }
    }
}

public sealed class AudioEffect : IEffectExecutor
{
    public string EffectId => EffectIds.AudioChaos;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        var parsed = context.Item.Parsed;
        switch (parsed.AudioAction)
        {
            case AudioEffectMode.MuteOnly:
                await ExecuteMuteAsync(context.Item.DurationSeconds, context.CancellationToken);
                break;

            case AudioEffectMode.TtsOnly:
                await ExecuteTtsAsync(parsed.TtsText, context.Item.Effect.VolumePercent, context.CancellationToken);
                break;

            case AudioEffectMode.SoundOnly:
            default:
                if (parsed.SelectedSound != null)
                {
                    await ExecuteSoundAsync(parsed.SelectedSound, context.Item.Effect.VolumePercent, context.CancellationToken);
                }
                break;
        }
    }

    private static async Task ExecuteMuteAsync(int durationSeconds, CancellationToken ct)
    {
#if WINDOWS
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        bool wasMuted = device.AudioEndpointVolume.Mute;

        device.AudioEndpointVolume.Mute = true;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(durationSeconds), ct);
        }
        finally
        {
            device.AudioEndpointVolume.Mute = wasMuted;
        }
#else
        await LinuxAudioBackend.MuteSystemAsync(durationSeconds, ct);
#endif
    }

    private static async Task ExecuteTtsAsync(string text, int volumePercent, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

#if WINDOWS
        await Task.Run(() =>
        {
            using var synth = new SpeechSynthesizer();
            synth.Volume = Math.Clamp(volumePercent, 0, 100);
            using var reg = ct.Register(() => synth.SpeakAsyncCancelAll());
            synth.Speak(text);
        }, ct);
#else
        await LinuxAudioBackend.SpeakTtsAsync(text, volumePercent, ct);
#endif
    }

    private static async Task ExecuteSoundAsync(SoundClipConfig clip, int defaultVolumePercent, CancellationToken ct)
    {
        if (!File.Exists(clip.FilePath))
        {
            throw new FileNotFoundException($"Sound file not found: {clip.FilePath}");
        }

        int volPercent = Math.Clamp(clip.VolumePercent > 0 ? clip.VolumePercent : defaultVolumePercent, 0, 100);

#if WINDOWS
        using var audioFile = new AudioFileReader(clip.FilePath);
        audioFile.Volume = volPercent / 100f;

        using var outputDevice = new WaveOutEvent();
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        outputDevice.PlaybackStopped += (_, _) => tcs.TrySetResult();

        outputDevice.Init(audioFile);
        outputDevice.Play();

        using var reg = ct.Register(() =>
        {
            outputDevice.Stop();
            tcs.TrySetCanceled();
        });

        await tcs.Task;
#else
        await LinuxAudioBackend.PlayAudioFileAsync(clip.FilePath, volPercent, ct);
#endif
    }
}
