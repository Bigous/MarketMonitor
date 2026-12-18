using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MarketMonitorUI.Components;

internal static class WindowCaption
{
    public static StackPanel Buttons(Window window, Button? options = null)
    {
        var maximize = CreateButton("□", "Maximizar", () => ToggleMaximized(window));
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property != Window.WindowStateProperty)
                return;

            bool maximized = window.WindowState == WindowState.Maximized;
            maximize.Content = maximized ? "❐" : "□";
            var label = maximized ? "Restaurar" : "Maximizar";
            AutomationProperties.SetName(maximize, label);
            ToolTip.SetTip(maximize, label);
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        if (options != null)
            buttons.Children.Add(options);
        buttons.Children.Add(CreateButton("−", "Minimizar", () => window.WindowState = WindowState.Minimized));
        buttons.Children.Add(maximize);
        buttons.Children.Add(CreateButton("×", "Fechar", window.Close));
        return buttons;
    }

    public static Button CreateButton(string glyph, string label, Action? action = null)
    {
        var button = new Button
        {
            Content = glyph,
            Width = 44,
            Height = 32,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
        };
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        if (action != null)
            button.Click += (_, _) => action();
        return button;
    }

    public static void ToggleMaximized(Window window) => window.WindowState =
        window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
