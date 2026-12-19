using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Platform;
using TwitchSillyRewards.Services;

namespace TwitchSillyRewards.Effects;

public sealed class FakePopupOrGooseEffect : IEffectExecutor
{
    public string EffectId => EffectIds.FakePopupOrGoose;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        if (context.Item.Parsed.PopupMode == PopupMode.DesktopGoose)
        {
            await RunDesktopGooseAsync(context);
        }
        else
        {
            await RunFakeErrorPopupAsync(context);
        }
    }

    private static async Task RunFakeErrorPopupAsync(EffectExecutionContext context)
    {
        var parsed = context.Item.Parsed;
        var closedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Window? dialog = null;

        await UiThread.InvokeAsync(() =>
        {
            PlatformHelper.PlayAlertBeep();

            dialog = new Window
            {
                Title = parsed.ErrorTitle,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true,
                Background = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                Foreground = Brushes.Black
            };

            var root = new StackPanel { Margin = new Thickness(18) };
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };

            var iconCircle = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromRgb(209, 52, 56)),
                Margin = new Thickness(0, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = "✕",
                    Foreground = Brushes.White,
                    FontSize = 18,
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            DockPanel.SetDock(iconCircle, Dock.Left);
            row.Children.Add(iconCircle);

            row.Children.Add(new TextBlock
            {
                Text = parsed.ErrorMessage,
                Foreground = Brushes.Black,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center
            });

            root.Children.Add(row);

            var btn = new Button
            {
                Content = parsed.ErrorButton,
                Background = new SolidColorBrush(Color.FromRgb(225, 225, 225)),
                Foreground = Brushes.Black,
                BorderBrush = new SolidColorBrush(Color.FromRgb(160, 160, 160)),
                BorderThickness = new Thickness(1),
                MinWidth = 96,
                Height = 30,
                HorizontalAlignment = HorizontalAlignment.Right,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(14, 2, 14, 2)
            };
            btn.Click += (_, _) => dialog.Close();
            root.Children.Add(btn);

            dialog.Content = root;
            dialog.Closed += (_, _) => closedTcs.TrySetResult();
            dialog.Show();
        });

        try
        {
            using var reg = context.CancellationToken.Register(() =>
                UiThread.InvokeAsync(() => dialog?.Close()));

            var timeout = Task.Delay(TimeSpan.FromSeconds(Math.Max(5, context.Item.DurationSeconds)), context.CancellationToken);
            await Task.WhenAny(closedTcs.Task, timeout);
        }
        finally
        {
            await UiThread.InvokeAsync(() =>
            {
                if (dialog is { IsVisible: true })
                {
                    dialog.Close();
                }
            });
        }
    }

    private static async Task RunDesktopGooseAsync(EffectExecutionContext context)
    {
        Window? overlay = null;
        Canvas? canvas = null;
        Control? gooseSprite = null;

        double x = -80;
        double y = 300;
        double vx = 6.5;
        double vy = 2.0;

        await UiThread.InvokeAsync(() =>
        {
            overlay = ScreenOverlayEffect.CreateClickThroughFullScreenWindow();
            canvas = new Canvas();
            gooseSprite = BuildGooseVisual();
            Canvas.SetLeft(gooseSprite, x);
            Canvas.SetTop(gooseSprite, y);
            canvas.Children.Add(gooseSprite);
            overlay.Content = canvas;
            overlay.Show();
        });

        try
        {
            var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);
            int tick = 0;

            while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
            {
                tick++;
                await UiThread.InvokeAsync(() =>
                {
                    if (overlay == null || canvas == null || gooseSprite == null) return;

                    x += vx;
                    y += vy;

                    if (x > overlay.Width - 80 || x < 10) vx = -vx;
                    if (y > overlay.Height - 80 || y < 10) vy = -vy;

                    Canvas.SetLeft(gooseSprite, x);
                    Canvas.SetTop(gooseSprite, y);

                    // Leave tiny footprints occasionally
                    if (tick % 10 == 0)
                    {
                        var print = new Ellipse
                        {
                            Width = 6,
                            Height = 4,
                            Fill = new SolidColorBrush(Color.FromArgb(140, 235, 140, 30))
                        };
                        Canvas.SetLeft(print, x + 22);
                        Canvas.SetTop(print, y + 54);
                        canvas.Children.Insert(0, print);
                        if (canvas.Children.Count > 35)
                        {
                            canvas.Children.RemoveAt(0);
                        }
                    }

                    // Occasionally honk & tug cursor slightly toward the goose
                    if (tick % 45 == 0)
                    {
                        PlatformHelper.PlayNotificationChime();
#if WINDOWS
                        if (NativeInterop.GetCursorPos(out var pt))
                        {
                            int nx = pt.x + (int)Math.Sign(x + 30 - pt.x) * 35;
                            int ny = pt.y + (int)Math.Sign(y + 30 - pt.y) * 35;
                            NativeInterop.SetCursorPos(nx, ny);
                        }
#else
                        _ = TugLinuxCursorAsync((int)x + 30, (int)y + 30);
#endif
                    }
                });

                await Task.Delay(33, context.CancellationToken);
            }
        }
        finally
        {
            if (overlay != null)
            {
                await UiThread.InvokeAsync(() => overlay.Close());
            }
        }
    }

#if !WINDOWS
    private static async Task TugLinuxCursorAsync(int targetX, int targetY)
    {
        if (!PlatformHelper.IsCommandAvailable("xdotool")) return;
        try
        {
            var (code, stdout, _) = await PlatformHelper.RunCommandAsync("xdotool", ["getmouselocation", "--shell"]);
            if (code != 0) return;
            int cx = 0, cy = 0;
            foreach (var line in stdout.Split('\n'))
            {
                if (line.StartsWith("X=", StringComparison.Ordinal))
                    int.TryParse(line[2..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cx);
                else if (line.StartsWith("Y=", StringComparison.Ordinal))
                    int.TryParse(line[2..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cy);
            }
            int nx = cx + Math.Sign(targetX - cx) * 35;
            int ny = cy + Math.Sign(targetY - cy) * 35;
            await PlatformHelper.RunCommandAsync("xdotool", ["mousemove", nx.ToString(CultureInfo.InvariantCulture), ny.ToString(CultureInfo.InvariantCulture)]);
        }
        catch { }
    }
#endif

    private static Grid BuildGooseVisual()
    {
        var grid = new Grid { Width = 64, Height = 64 };
        // Body
        grid.Children.Add(new Ellipse
        {
            Width = 40,
            Height = 26,
            Fill = Brushes.White,
            Stroke = Brushes.LightGray,
            StrokeThickness = 1.5,
            Margin = new Thickness(4, 24, 20, 14)
        });
        // Neck & head
        grid.Children.Add(new Rectangle
        {
            Width = 12,
            Height = 24,
            RadiusX = 6,
            RadiusY = 6,
            Fill = Brushes.White,
            Margin = new Thickness(34, 8, 18, 32)
        });
        grid.Children.Add(new Ellipse
        {
            Width = 16,
            Height = 14,
            Fill = Brushes.White,
            Margin = new Thickness(34, 4, 14, 46)
        });
        // Orange beak
        grid.Children.Add(new Polygon
        {
            Points = [new Point(48, 9), new Point(62, 12), new Point(48, 15)],
            Fill = Brushes.Orange
        });
        // Eye
        grid.Children.Add(new Ellipse
        {
            Width = 3,
            Height = 3,
            Fill = Brushes.Black,
            Margin = new Thickness(43, 8, 18, 53)
        });
        return grid;
    }
}

public sealed class CapsLockOrControllerEffect : IEffectExecutor
{
    public string EffectId => EffectIds.CapsLockOrController;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        if (context.Item.Effect.ChaosMode == ChaosMode.VirtualController)
        {
            context.LogInfo("Virtual Controller disconnect is unavailable; falling back to Super/Windows Key Spam.");
        }

        int intervalMs = Math.Clamp(context.Item.Effect.IntervalMs, 150, 5000);
        var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);

        while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
        {
#if WINDOWS
            await NativeInterop.SendKeyPressAsync(0x5B, 60, context.CancellationToken); // VK_LWIN
#else
            if (PlatformHelper.IsCommandAvailable("xdotool"))
            {
                await PlatformHelper.RunCommandAsync("xdotool", ["key", "Super_L"], context.CancellationToken);
            }
#endif
            var remaining = (end - DateTimeOffset.UtcNow).TotalMilliseconds;
            if (remaining <= 0) break;
            await Task.Delay((int)Math.Min(intervalMs, remaining), context.CancellationToken);
        }
    }
}
