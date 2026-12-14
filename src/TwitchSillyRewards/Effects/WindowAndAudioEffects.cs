using System.IO;
using System.Speech.Synthesis;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;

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
                NativeInterop.SendAltTab();
            }
            else
            {
                var hwnd = NativeInterop.GetForegroundWindow();
                if (hwnd != 0)
                {
                    NativeInterop.ShowWindow(hwnd, NativeInterop.SW_MINIMIZE);
                }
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
    }

    private static async Task ExecuteTtsAsync(string text, int volumePercent, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        await Task.Run(() =>
        {
            using var synth = new SpeechSynthesizer();
            synth.Volume = Math.Clamp(volumePercent, 0, 100);
            using var reg = ct.Register(() => synth.SpeakAsyncCancelAll());
            synth.Speak(text);
        }, ct);
    }

    private static async Task ExecuteSoundAsync(SoundClipConfig clip, int defaultVolumePercent, CancellationToken ct)
    {
        if (!File.Exists(clip.FilePath))
        {
            throw new FileNotFoundException($"Sound file not found: {clip.FilePath}");
        }

        using var audioFile = new AudioFileReader(clip.FilePath);
        float vol = Math.Clamp((clip.VolumePercent > 0 ? clip.VolumePercent : defaultVolumePercent) / 100f, 0f, 1f);
        audioFile.Volume = vol;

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
    }
}
