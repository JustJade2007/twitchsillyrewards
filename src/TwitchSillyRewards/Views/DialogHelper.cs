using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace TwitchSillyRewards.Views;

public static class DialogHelper
{
    public static async Task ShowMessageAsync(Window owner, string title, string message)
    {
        var dialog = BuildBaseDialog(title, message, out var buttonsPanel);
        var okBtn = new Button { Content = "OK", MinWidth = 84 };
        okBtn.Classes.Add("primary");
        okBtn.Click += (_, _) => dialog.Close();
        buttonsPanel.Children.Add(okBtn);
        await dialog.ShowDialog(owner);
    }

    public static async Task<bool> ShowConfirmAsync(Window owner, string title, string message)
    {
        bool result = false;
        var dialog = BuildBaseDialog(title, message, out var buttonsPanel);

        var cancelBtn = new Button { Content = "No", MinWidth = 84 };
        cancelBtn.Classes.Add("secondary");
        cancelBtn.Click += (_, _) =>
        {
            result = false;
            dialog.Close();
        };

        var yesBtn = new Button { Content = "Yes", MinWidth = 84 };
        yesBtn.Classes.Add("danger");
        yesBtn.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };

        buttonsPanel.Children.Add(cancelBtn);
        buttonsPanel.Children.Add(yesBtn);
        await dialog.ShowDialog(owner);
        return result;
    }

    private static Window BuildBaseDialog(string title, string message, out StackPanel buttonsPanel)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#18181B"))
        };

        buttonsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 16, 0, 0)
        };

        var root = new StackPanel { Margin = new Thickness(20) };
        root.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.Parse("#EFEFF1"))
        });
        root.Children.Add(buttonsPanel);
        dialog.Content = root;
        return dialog;
    }
}
