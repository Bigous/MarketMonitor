using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace MarketMonitorUI.Components;

internal static class MessageDialog
{
    public static async Task ShowAsync(string title, string message, Window owner)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 440,
            CanResize = false,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var close = new Button { Content = "OK", IsDefault = true, IsCancel = true };
        close.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, close },
        };
        await dialog.ShowDialog(owner);
    }
}
