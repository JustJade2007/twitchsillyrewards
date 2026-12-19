using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Platform;
using TwitchSillyRewards.Services;

namespace TwitchSillyRewards.Views;

public partial class HudOverlayWindow : Window
{
    private readonly ConfigService _configService;
    private readonly EffectQueueService _queueService;
    private bool _wasVisible;
    private DateTimeOffset _lastRaiseUtc = DateTimeOffset.MinValue;

    public HudOverlayWindow(ConfigService configService, EffectQueueService queueService)
    {
        InitializeComponent();
        _configService = configService;
        _queueService = queueService;

        Opened += (_, _) => PlatformHelper.SetWindowClickThrough(this);

        _queueService.StateChanged += () => UiThread.InvokeAsync(RefreshHud);
        RefreshHud();
    }

    public void RefreshHud()
    {
        var cfg = _configService.Current;
        if (!cfg.NativeHudEnabled || (_queueService.ActiveItems.Count == 0 && _queueService.PendingItems.Count == 0))
        {
            _wasVisible = false;
            Hide();
            return;
        }

        HudStack.Children.Clear();
        foreach (var item in _queueService.ActiveItems)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(225, 24, 24, 27)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(145, 71, 255)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 10),
                Margin = new Thickness(0, 0, 0, 8),
                MinWidth = 260
            };

            var stack = new StackPanel();
            var top = new DockPanel();
            var timerText = new TextBlock
            {
                Text = $"{item.RemainingSeconds:0.0}s",
                Foreground = new SolidColorBrush(Color.FromRgb(0, 230, 118)),
                FontWeight = FontWeight.Bold,
                FontSize = 14
            };
            DockPanel.SetDock(timerText, Dock.Right);
            top.Children.Add(timerText);
            top.Children.Add(new TextBlock
            {
                Text = item.Effect.DisplayName,
                Foreground = Brushes.White,
                FontWeight = FontWeight.Bold,
                FontSize = 14
            });
            stack.Children.Add(top);

            stack.Children.Add(new TextBlock
            {
                Text = $"@{item.Redemption.ViewerName}",
                Foreground = new SolidColorBrush(Color.FromRgb(173, 173, 184)),
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            });

            if (!string.IsNullOrWhiteSpace(item.Parsed.CensoredComment))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"\"{item.Parsed.CensoredComment}\"",
                    Foreground = new SolidColorBrush(Color.FromRgb(239, 239, 241)),
                    FontStyle = FontStyle.Italic,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }

            double pct = item.DurationSeconds > 0 ? Math.Clamp(item.RemainingSeconds / item.DurationSeconds, 0, 1) : 0;
            stack.Children.Add(new ProgressBar
            {
                Minimum = 0,
                Maximum = 1,
                Value = pct,
                Height = 4,
                MinWidth = 200,
                Margin = new Thickness(0, 6, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(145, 71, 255)),
                Background = new SolidColorBrush(Color.FromRgb(38, 38, 44))
            });

            card.Child = stack;
            HudStack.Children.Add(card);
        }

        if (_queueService.PendingItems.Count > 0)
        {
            HudStack.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(215, 24, 24, 27)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(38, 38, 44)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = $"+{_queueService.PendingItems.Count} queued",
                    Foreground = new SolidColorBrush(Color.FromRgb(173, 173, 184)),
                    FontSize = 11
                }
            });
        }

        Show();
        UpdateCornerPosition(cfg.NativeHudCorner);

        if (!_wasVisible)
        {
            _wasVisible = true;
            Topmost = true;
            PlatformHelper.SetWindowClickThrough(this);
            _lastRaiseUtc = DateTimeOffset.UtcNow;
        }
        else if (DateTimeOffset.UtcNow - _lastRaiseUtc >= TimeSpan.FromSeconds(1))
        {
            PlatformHelper.EnsureWindowAlwaysOnTop(this);
            _lastRaiseUtc = DateTimeOffset.UtcNow;
        }
    }

    private void UpdateCornerPosition(HudCorner corner)
    {
        UpdateLayout();
        var primary = Screens.Primary;
        if (primary == null)
        {
            return;
        }

        var area = primary.WorkingArea;
        double scaling = primary.Scaling;
        int w = (int)Math.Ceiling(Bounds.Width * scaling);
        int h = (int)Math.Ceiling(Bounds.Height * scaling);

        int left = corner is HudCorner.TopRight or HudCorner.BottomRight
            ? area.Right - w
            : area.X;
        int top = corner is HudCorner.BottomLeft or HudCorner.BottomRight
            ? area.Bottom - h
            : area.Y;

        Position = new PixelPoint(left, top);
    }
}
