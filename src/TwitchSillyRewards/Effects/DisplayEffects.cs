using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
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
        }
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
        bool heavy = context.Item.Parsed.BlurMode == BlurIntensityMode.Heavy;

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
                ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);

            double scale = heavy ? 0.68 : 0.50;
            double width = bounds.Width * scale;
            double height = bounds.Height * scale;

            blurWindow = ScreenOverlayEffect.CreateClickThroughFullScreenWindow();
            blurWindow.Width = width;
            blurWindow.Height = height;
            blurWindow.Left = bounds.Left + (bounds.Width - width) / 2.0;
            blurWindow.Top = bounds.Top + (bounds.Height - height) / 2.0;
            blurWindow.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            blurWindow.SourceInitialized += (_, _) =>
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(blurWindow).Handle;
                NativeInterop.EnableWindowBlur(hwnd, false);
            };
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
                await Application.Current.Dispatcher.InvokeAsync(() => blurWindow.Close());
            }
        }
    }
}
