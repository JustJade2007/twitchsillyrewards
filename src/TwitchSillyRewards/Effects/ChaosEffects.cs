using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;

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

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            SystemSounds.Hand.Play();

            dialog = new Window
            {
                Title = parsed.ErrorTitle,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true,
                Background = new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                Foreground = Brushes.Black
            };
            dialog.Resources[typeof(TextBlock)] = new Style(typeof(TextBlock))
            {
                Setters = { new Setter(TextBlock.ForegroundProperty, Brushes.Black) }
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
                    FontWeight = FontWeights.Bold,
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
                Content = new TextBlock
                {
                    Text = parsed.ErrorButton,
                    Foreground = Brushes.Black,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                Background = new SolidColorBrush(Color.FromRgb(225, 225, 225)),
                Foreground = Brushes.Black,
                BorderBrush = new SolidColorBrush(Color.FromRgb(160, 160, 160)),
                BorderThickness = new Thickness(1),
                MinWidth = 96,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Right,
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
                Application.Current.Dispatcher.InvokeAsync(() => dialog?.Close()));

            var timeout = Task.Delay(TimeSpan.FromSeconds(Math.Max(5, context.Item.DurationSeconds)), context.CancellationToken);
            await Task.WhenAny(closedTcs.Task, timeout);
        }
        finally
        {
            await Application.Current.Dispatcher.InvokeAsync(() =>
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
        UIElement? gooseSprite = null;

        double x = -80;
        double y = 300;
        double vx = 6.5;
        double vy = 2.0;

        await Application.Current.Dispatcher.InvokeAsync(() =>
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
                await Application.Current.Dispatcher.InvokeAsync(() =>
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
                        SystemSounds.Beep.Play();
                        if (NativeInterop.GetCursorPos(out var pt))
                        {
                            int nx = pt.x + (int)Math.Sign(x + 30 - pt.x) * 35;
                            int ny = pt.y + (int)Math.Sign(y + 30 - pt.y) * 35;
                            NativeInterop.SetCursorPos(nx, ny);
                        }
                    }
                });

                await Task.Delay(33, context.CancellationToken);
            }
        }
        finally
        {
            if (overlay != null)
            {
                await Application.Current.Dispatcher.InvokeAsync(() => overlay.Close());
            }
        }
    }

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
            context.LogInfo("Virtual Controller disconnect requires ViGEmBus driver; falling back to Windows Key Spam.");
        }

        int intervalMs = Math.Clamp(context.Item.Effect.IntervalMs, 150, 5000);
        var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);

        while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
        {
            await NativeInterop.SendKeyPressAsync(0x5B, 60, context.CancellationToken); // VK_LWIN
            var remaining = (end - DateTimeOffset.UtcNow).TotalMilliseconds;
            if (remaining <= 0) break;
            await Task.Delay((int)Math.Min(intervalMs, remaining), context.CancellationToken);
        }
    }
}
