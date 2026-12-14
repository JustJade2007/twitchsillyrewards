using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NAudio.Wave;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;

namespace TwitchSillyRewards.Effects;

public sealed class ColorFilterEffect : IEffectExecutor
{
    public string EffectId => EffectIds.ColorFilter;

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

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        bool initialized = false;
        await Application.Current.Dispatcher.InvokeAsync(() =>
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
            await Application.Current.Dispatcher.InvokeAsync(ResetColorFilter);
        }
    }

    public static void ResetColorFilter()
    {
        try
        {
            var identity = new NativeInterop.MAGCOLOREFFECT { transform = IdentityMatrix };
            NativeInterop.MagSetFullscreenColorEffect(ref identity);
            NativeInterop.MagUninitialize();
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}

public sealed class RotateScreenEffect : IEffectExecutor
{
    public string EffectId => EffectIds.RotateScreen;
    private static int _originalOrientation = NativeInterop.DMDO_DEFAULT;
    private static bool _hasSavedOrientation;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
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
    }

    public static void RestoreDisplayOrientation()
    {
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
    }
}

public sealed class ScreenOverlayEffect : IEffectExecutor
{
    public string EffectId => EffectIds.ScreenOverlay;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        Window? overlayWindow = null;
        var mode = context.Item.Parsed.OverlayMode;
        double targetOpacity = Math.Clamp(context.Item.Effect.OverlayOpacity, 0.1, 1.0);

        await Application.Current.Dispatcher.InvokeAsync(() =>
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
                    Center = new Point(0.5, 0.5),
                    GradientOrigin = new Point(0.5, 0.5),
                    RadiusX = 0.55,
                    RadiusY = 0.55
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
            flashbangAudioTask = Task.Run(() => PlayEmbeddedFlashbangAudio(volume, context.CancellationToken), context.CancellationToken);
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
                    await Application.Current.Dispatcher.InvokeAsync(() => overlayWindow.Opacity = newOpacity);
                }
                await Task.Delay(delayMs, context.CancellationToken);
            }
        }
        finally
        {
            if (overlayWindow != null)
            {
                await Application.Current.Dispatcher.InvokeAsync(() => overlayWindow.Close());
            }

            if (flashbangAudioTask != null)
            {
                try { await flashbangAudioTask; } catch { }
            }
        }
    }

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

    public static Window CreateClickThroughFullScreenWindow()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
            ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);

        var win = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            IsHitTestVisible = false,
            Focusable = false,
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Background = Brushes.Transparent
        };

        win.SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            int exStyle = NativeInterop.GetWindowLong(hwnd, NativeInterop.GWL_EXSTYLE);
            NativeInterop.SetWindowLong(
                hwnd,
                NativeInterop.GWL_EXSTYLE,
                exStyle | NativeInterop.WS_EX_LAYERED | NativeInterop.WS_EX_TRANSPARENT | NativeInterop.WS_EX_NOACTIVATE | NativeInterop.WS_EX_TOOLWINDOW);
        };

        return win;
    }
}

public sealed class BlurScreenEffect : IEffectExecutor
{
    public string EffectId => EffectIds.BlurScreen;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        Window? blurWindow = null;
        Image? imageControl = null;
        System.Windows.Media.Imaging.WriteableBitmap? writeable = null;

        var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
            ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);

        bool heavy = context.Item.Parsed.BlurMode == BlurIntensityMode.Heavy;
        double blurRadius = heavy ? 14.0 : 7.0;
        int capW = Math.Max(320, bounds.Width / 2);
        int capH = Math.Max(180, bounds.Height / 2);

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            writeable = new System.Windows.Media.Imaging.WriteableBitmap(
                capW, capH, 96, 96, PixelFormats.Bgra32, null);

            imageControl = new Image
            {
                Source = writeable,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.BlurEffect
                {
                    Radius = blurRadius,
                    KernelType = System.Windows.Media.Effects.KernelType.Gaussian,
                    RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
                }
            };

            blurWindow = ScreenOverlayEffect.CreateClickThroughFullScreenWindow();
            blurWindow.Content = imageControl;
            blurWindow.SourceInitialized += (_, _) =>
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(blurWindow).Handle;
                NativeInterop.SetWindowDisplayAffinity(hwnd, NativeInterop.WDA_EXCLUDEFROMCAPTURE);
            };
            blurWindow.Show();
        });

        using var fullBmp = new System.Drawing.Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var fullG = System.Drawing.Graphics.FromImage(fullBmp);
        using var smallBmp = new System.Drawing.Bitmap(capW, capH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var smallG = System.Drawing.Graphics.FromImage(smallBmp);
        smallG.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;

        try
        {
            var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);
            while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
            {
                fullG.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, System.Drawing.CopyPixelOperation.SourceCopy);
                smallG.DrawImage(fullBmp, 0, 0, capW, capH);

                var rect = new System.Drawing.Rectangle(0, 0, capW, capH);
                var bmpData = smallBmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        if (writeable == null) return;
                        writeable.WritePixels(
                            new Int32Rect(0, 0, capW, capH),
                            bmpData.Scan0,
                            bmpData.Stride * capH,
                            bmpData.Stride);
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
                await Application.Current.Dispatcher.InvokeAsync(() => blurWindow.Close());
            }
        }
    }
}
