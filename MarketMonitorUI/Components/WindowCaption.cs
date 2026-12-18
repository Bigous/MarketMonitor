using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MarketMonitorUI.Components;

internal static class WindowCaption
{
    public static StackPanel Buttons(Window window, Button? options = null, double height = 32, double iconScale = 1)
    {
        double iconSize = 12 * iconScale;
        const string maximizeIcon = "M 3,3 H 13 V 13 H 3 Z";
        const string restoreIcon = "M 5,5 V 2 H 14 V 11 H 11 M 2,5 H 11 V 14 H 2 Z";
        var maximize = CreateButton("", "Maximizar", () => ToggleMaximized(window));
        maximize.Content = CreateIcon(maximizeIcon, iconSize, caption: true);
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property != Window.WindowStateProperty)
                return;

            bool maximized = window.WindowState == WindowState.Maximized;
            maximize.Content = CreateIcon(maximized ? restoreIcon : maximizeIcon, iconSize, caption: true);
            var label = maximized ? "Restaurar" : "Maximizar";
            AutomationProperties.SetName(maximize, label);
            ToolTip.SetTip(maximize, label);
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        if (options != null)
            buttons.Children.Add(options);
        var minimize = CreateButton("", "Minimizar", () => window.WindowState = WindowState.Minimized);
        minimize.Content = CreateIcon("M 3,3 M 3,8 H 13 M 13,13", iconSize, caption: true);
        buttons.Children.Add(minimize);
        buttons.Children.Add(maximize);
        var close = CreateButton("", "Fechar", window.Close);
        close.Content = CreateIcon("M 3,3 L 13,13 M 13,3 L 3,13", iconSize, caption: true);
        buttons.Children.Add(close);
        foreach (var child in buttons.Children)
            child.Height = height;
        return buttons;
    }

    public static Avalonia.Controls.Shapes.Path CreateIcon(string path, double size = 12, bool caption = false) => new()
    {
        Data = Geometry.Parse(path),
        Classes = { caption ? "captionIcon" : "monitorIcon" },
        StrokeThickness = 1.2,
        Stretch = Stretch.Uniform,
        Width = size,
        Height = size,
    };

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
