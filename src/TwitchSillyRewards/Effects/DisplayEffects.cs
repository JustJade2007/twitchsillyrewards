using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
#if WINDOWS
using NAudio.Wave;
#endif
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Platform;
using TwitchSillyRewards.Services;

namespace TwitchSillyRewards.Effects;

public sealed class ColorFilterEffect : IEffectExecutor
{
    public string EffectId => EffectIds.ColorFilter;

#if WINDOWS
    private static readonly float[] IdentityMatrix =
    [
        1f, 0f, 0f, 0f, 0f,
        0f, 1f, 0f, 0f, 0f,
        0f, 0f, 1f, 0f, 0f,
        0f, 0f, 0f, 1f, 0f,
        0f, 0f, 0f, 0f, 1f
    ];

    private static readonly float[] InvertMatrix =
    [
        -1f,  0f,  0f, 0f, 0f,
         0f, -1f,  0f, 0f, 0f,
         0f,  0f, -1f, 0f, 0f,
         0f,  0f,  0f, 1f, 0f,
         1f,  1f,  1f, 0f, 1f
    ];

    private static readonly float[] GrayscaleMatrix =
    [
        0.299f, 0.299f, 0.299f, 0f, 0f,
        0.587f, 0.587f, 0.587f, 0f, 0f,
        0.114f, 0.114f, 0.114f, 0f, 0f,
        0f,     0f,     0f,     1f, 0f,
        0f,     0f,     0f,     0f, 1f
    ];
#else
    private static bool _linuxInverted;
#endif

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
#if WINDOWS
        bool initialized = false;
        await UiThread.InvokeAsync(() =>
        {
            initialized = NativeInterop.MagInitialize();
            if (initialized)
            {
                var matrix = new NativeInterop.MAGCOLOREFFECT
                {
                    transform = context.Item.Parsed.ColorMode == ColorFilterMode.Grayscale
                        ? GrayscaleMatrix
                        : InvertMatrix
                };
                NativeInterop.MagSetFullscreenColorEffect(ref matrix);
            }
        });

        if (!initialized)
        {
            throw new InvalidOperationException("Windows Magnification API failed to initialize.");
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            await UiThread.InvokeAsync(ResetColorFilter);
        }
#else
        if (context.Item.Parsed.ColorMode == ColorFilterMode.Invert && PlatformHelper.IsCommandAvailable("xcalib"))
        {
            var (code, _, _) = await PlatformHelper.RunCommandAsync("xcalib", ["-invert", "-alter"], context.CancellationToken);
            if (code == 0)
            {
                _linuxInverted = true;
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
                }
                finally
                {
                    ResetColorFilter();
                }
                return;
            }
        }

        // Fallback overlay for Grayscale or when xcalib is unavailable
        Window? filterWin = null;
        await UiThread.InvokeAsync(() =>
        {
            filterWin = ScreenOverlayEffect.CreateClickThroughFullScreenWindow();
            filterWin.Background = context.Item.Parsed.ColorMode == ColorFilterMode.Grayscale
                ? new SolidColorBrush(Color.FromArgb(130, 128, 128, 128))
                : new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
            filterWin.Show();
        });

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            if (filterWin != null)
            {
                await UiThread.InvokeAsync(() => filterWin.Close());
            }
        }
#endif
    }

    public static void ResetColorFilter()
    {
        try
        {
#if WINDOWS
            var identity = new NativeInterop.MAGCOLOREFFECT { transform = IdentityMatrix };
            NativeInterop.MagSetFullscreenColorEffect(ref identity);
            NativeInterop.MagUninitialize();
#else
            if (_linuxInverted && PlatformHelper.IsCommandAvailable("xcalib"))
            {
                _linuxInverted = false;
                PlatformHelper.RunCommandAsync("xcalib", ["-invert", "-alter"], CancellationToken.None).GetAwaiter().GetResult();
            }
#endif
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}

public sealed partial class RotateScreenEffect : IEffectExecutor
{
    public string EffectId => EffectIds.RotateScreen;
#if WINDOWS
    private static int _originalOrientation = NativeInterop.DMDO_DEFAULT;
    private static bool _hasSavedOrientation;
#else
    private static string? _rotatedLinuxOutput;
#endif

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
#if WINDOWS
        var devMode = new NativeInterop.DEVMODE
        {
            dmSize = (short)Marshal.SizeOf<NativeInterop.DEVMODE>()
        };

        if (!NativeInterop.EnumDisplaySettings(null, NativeInterop.ENUM_CURRENT_SETTINGS, ref devMode))
        {
            throw new InvalidOperationException("Unable to read primary display settings.");
        }

        _originalOrientation = devMode.dmDisplayOrientation;
        _hasSavedOrientation = true;

        devMode.dmDisplayOrientation = NativeInterop.DMDO_180;
        devMode.dmFields |= NativeInterop.DM_DISPLAYORIENTATION;

        int res = NativeInterop.ChangeDisplaySettingsEx(null, ref devMode, 0, 0, 0);
        if (res != NativeInterop.DISP_CHANGE_SUCCESSFUL)
        {
            throw new InvalidOperationException($"Display rotation failed with code {res}.");
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            RestoreDisplayOrientation();
        }
#else
        if (!PlatformHelper.IsCommandAvailable("xrandr"))
        {
            throw new InvalidOperationException("xrandr is required for screen rotation on Linux.");
        }

        var output = await FindPrimaryOutputAsync(context.CancellationToken)
            ?? throw new InvalidOperationException("No active xrandr display output found.");

        var (code, _, stderr) = await PlatformHelper.RunCommandAsync(
            "xrandr", ["--output", output, "--rotate", "inverted"], context.CancellationToken);
        if (code != 0)
        {
            throw new InvalidOperationException($"xrandr rotation failed: {stderr}".Trim());
        }

        _rotatedLinuxOutput = output;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            RestoreDisplayOrientation();
        }
#endif
    }

    public static void RestoreDisplayOrientation()
    {
#if WINDOWS
        if (!_hasSavedOrientation)
        {
            return;
        }

        try
        {
            var devMode = new NativeInterop.DEVMODE
            {
                dmSize = (short)Marshal.SizeOf<NativeInterop.DEVMODE>()
            };
            if (NativeInterop.EnumDisplaySettings(null, NativeInterop.ENUM_CURRENT_SETTINGS, ref devMode))
            {
                devMode.dmDisplayOrientation = _originalOrientation;
                devMode.dmFields |= NativeInterop.DM_DISPLAYORIENTATION;
                NativeInterop.ChangeDisplaySettingsEx(null, ref devMode, 0, 0, 0);
            }
            _hasSavedOrientation = false;
        }
        catch
        {
            // Ignore cleanup errors
        }
#else
        if (string.IsNullOrWhiteSpace(_rotatedLinuxOutput))
        {
            return;
        }

        try
        {
            var output = _rotatedLinuxOutput;
            _rotatedLinuxOutput = null;
            PlatformHelper.RunCommandAsync("xrandr", ["--output", output, "--rotate", "normal"], CancellationToken.None)
                .GetAwaiter().GetResult();
        }
        catch
        {
            // Ignore cleanup errors
        }
#endif
    }

#if !WINDOWS
    private static async Task<string?> FindPrimaryOutputAsync(CancellationToken ct)
    {
        var (code, stdout, _) = await PlatformHelper.RunCommandAsync("xrandr", ["--query"], ct);
        if (code != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            return null;
        }

        string? firstConnected = null;
        foreach (var line in stdout.Split('\n'))
        {
            var m = XrandrOutputRegex().Match(line);
            if (!m.Success) continue;

            var name = m.Groups[1].Value;
            if (line.Contains(" primary ", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
            firstConnected ??= name;
        }

        return firstConnected;
    }

    [GeneratedRegex(@"^(\S+)\s+connected\b")]
    private static partial Regex XrandrOutputRegex();
#endif
}

public sealed class ScreenOverlayEffect : IEffectExecutor
{
    public string EffectId => EffectIds.ScreenOverlay;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        Window? overlayWindow = null;
        var mode = context.Item.Parsed.OverlayMode;
        double targetOpacity = Math.Clamp(context.Item.Effect.OverlayOpacity, 0.1, 1.0);

        await UiThread.InvokeAsync(() =>
        {
            overlayWindow = CreateClickThroughFullScreenWindow();

            if (mode == ScreenOverlayMode.Flashbang)
            {
                overlayWindow.Background = new SolidColorBrush(Colors.White);
                overlayWindow.Opacity = 1.0;
            }
            else if (mode == ScreenOverlayMode.Dim)
            {
                overlayWindow.Background = new SolidColorBrush(Colors.Black);
                overlayWindow.Opacity = targetOpacity;
            }
            else // Vignette
            {
                var brush = new RadialGradientBrush
                {
                    Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                    GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                    RadiusX = new RelativeScalar(0.55, RelativeUnit.Relative),
                    RadiusY = new RelativeScalar(0.55, RelativeUnit.Relative)
                };
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.25));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(245, 0, 0, 0), 0.85));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 1.0));
                overlayWindow.Background = brush;
                overlayWindow.Opacity = targetOpacity;
            }

            overlayWindow.Show();
        });

        Task? flashbangAudioTask = null;
        if (mode == ScreenOverlayMode.Flashbang && context.Item.Effect.VolumePercent > 0)
        {
            float volume = Math.Clamp(context.Item.Effect.VolumePercent / 100f, 0f, 1f);
#if WINDOWS
            flashbangAudioTask = Task.Run(() => PlayEmbeddedFlashbangAudio(volume, context.CancellationToken), context.CancellationToken);
#else
            flashbangAudioTask = Task.Run(() => LinuxAudioBackend.PlayEmbeddedFlashbangAsync(volume, context.CancellationToken), context.CancellationToken);
#endif
        }

        try
        {
            int steps = Math.Max(10, context.Item.DurationSeconds * 20);
            int delayMs = (context.Item.DurationSeconds * 1000) / steps;

            for (int i = 0; i < steps; i++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (mode == ScreenOverlayMode.Flashbang && overlayWindow != null)
                {
                    double progress = (double)i / steps;
                    double newOpacity = Math.Max(0, 1.0 - Math.Pow(progress, 1.6));
                    await UiThread.InvokeAsync(() => overlayWindow.Opacity = newOpacity);
                }
                await Task.Delay(delayMs, context.CancellationToken);
            }
        }
        finally
        {
            if (overlayWindow != null)
            {
                await UiThread.InvokeAsync(() => overlayWindow.Close());
            }

            if (flashbangAudioTask != null)
            {
                try { await flashbangAudioTask; } catch { }
            }
        }
    }

#if WINDOWS
    private static void PlayEmbeddedFlashbangAudio(float volume, CancellationToken ct)
    {
        using var resourceStream = typeof(ScreenOverlayEffect).Assembly
            .GetManifestResourceStream("TwitchSillyRewards.Assets.flashbang.mp3");
        if (resourceStream == null)
        {
            return;
        }

        using var ms = new MemoryStream();
        resourceStream.CopyTo(ms);
        ms.Position = 0;

        using var reader = new Mp3FileReader(ms);
        using var output = new WaveOutEvent();
        using var done = new ManualResetEventSlim(false);
        output.PlaybackStopped += (_, _) => done.Set();

        output.Volume = volume;
        output.Init(reader);
        output.Play();

        using var reg = ct.Register(() =>
        {
            try { output.Stop(); } catch { }
            done.Set();
        });

        done.Wait(ct);
    }
#endif

    public static PixelRect GetPrimaryScreenBounds(out double scaling)
    {
        var primary = Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow?.Screens.Primary
            : null;

        scaling = primary?.Scaling ?? 1.0;
        return primary?.Bounds ?? new PixelRect(0, 0, 1920, 1080);
    }

    public static Window CreateClickThroughFullScreenWindow(bool excludeFromCapture = false)
    {
        var bounds = GetPrimaryScreenBounds(out double scaling);

        var win = new Window
        {
            SystemDecorations = SystemDecorations.None,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            IsHitTestVisible = false,
            Focusable = false,
            CanResize = false,
            Position = bounds.Position,
            Width = bounds.Width / scaling,
            Height = bounds.Height / scaling,
            Background = Brushes.Transparent
        };

        win.Opened += (_, _) => PlatformHelper.SetWindowClickThrough(win, excludeFromCapture);
        return win;
    }
}

public sealed class BlurScreenEffect : IEffectExecutor
{
    public string EffectId => EffectIds.BlurScreen;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        Window? blurWindow = null;
        bool heavy = context.Item.Parsed.BlurMode == BlurIntensityMode.Heavy;

#if WINDOWS
        Image? imageControl = null;
        Avalonia.Media.Imaging.WriteableBitmap? writeable = null;

        var bounds = ScreenOverlayEffect.GetPrimaryScreenBounds(out _);
        double blurRadius = heavy ? 14.0 : 7.0;
        int capW = Math.Max(320, bounds.Width / 2);
        int capH = Math.Max(180, bounds.Height / 2);

        await UiThread.InvokeAsync(() =>
        {
            writeable = new Avalonia.Media.Imaging.WriteableBitmap(
                new PixelSize(capW, capH),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);

            imageControl = new Image
            {
                Source = writeable,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
                Effect = new Avalonia.Media.BlurEffect { Radius = blurRadius }
            };

            blurWindow = ScreenOverlayEffect.CreateClickThroughFullScreenWindow(excludeFromCapture: true);
            blurWindow.Content = imageControl;
            blurWindow.Show();
        });

        using var fullBmp = new System.Drawing.Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var fullG = System.Drawing.Graphics.FromImage(fullBmp);
        using var smallBmp = new System.Drawing.Bitmap(capW, capH, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var smallG = System.Drawing.Graphics.FromImage(smallBmp);
        smallG.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;

        try
        {
            var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);
            while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
            {
                fullG.CopyFromScreen(bounds.X, bounds.Y, 0, 0, new System.Drawing.Size(bounds.Width, bounds.Height), System.Drawing.CopyPixelOperation.SourceCopy);
                smallG.DrawImage(fullBmp, 0, 0, capW, capH);

                var rect = new System.Drawing.Rectangle(0, 0, capW, capH);
                var bmpData = smallBmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                try
                {
                    await UiThread.InvokeAsync(() =>
                    {
                        if (writeable == null) return;
                        using var fb = writeable.Lock();
                        unsafe
                        {
                            Buffer.MemoryCopy(
                                bmpData.Scan0.ToPointer(),
                                fb.Address.ToPointer(),
                                fb.RowBytes * capH,
                                bmpData.Stride * capH);
                        }
                    });
                }
                finally
                {
                    smallBmp.UnlockBits(bmpData);
                }

                await Task.Delay(50, context.CancellationToken);
            }
        }
        finally
        {
            if (blurWindow != null)
            {
                await UiThread.InvokeAsync(() => blurWindow.Close());
            }
        }
#else
        await UiThread.InvokeAsync(() =>
        {
            blurWindow = ScreenOverlayEffect.CreateClickThroughFullScreenWindow();
            blurWindow.TransparencyLevelHint =
            [
                WindowTransparencyLevel.AcrylicBlur,
                WindowTransparencyLevel.Blur,
                WindowTransparencyLevel.Transparent
            ];
            blurWindow.Background = new SolidColorBrush(Color.FromArgb(heavy ? (byte)155 : (byte)95, 22, 22, 28));
            blurWindow.Show();
        });

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            if (blurWindow != null)
            {
                await UiThread.InvokeAsync(() => blurWindow.Close());
            }
        }
#endif
    }
}
