using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MarketMonitorUI.Components;

internal sealed class MainWindowPlacement
{
    private readonly Window window;
    private (PixelPoint Position, Size Size)? normalBounds;
    private bool updatePending;

    public MainWindowPlacement(Window window)
    {
        this.window = window;
        window.PositionChanged += (_, _) => TrackNormalBounds();
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Window.WindowStateProperty || change.Property == TopLevel.ClientSizeProperty)
                TrackNormalBounds();
        };
        window.Opened += (_, _) => TrackNormalBounds();
    }

    public Snapshot Capture()
    {
        var (position, size) = window.WindowState == WindowState.Normal
            ? (window.Position, window.ClientSize)
            : normalBounds ?? (window.Position, new Size(window.Width, window.Height));

        if (window.WindowState == WindowState.Maximized &&
            window.Screens.ScreenFromPoint(position) is { } normalScreen &&
            window.Screens.ScreenFromWindow(window) is { } maximizedScreen &&
            normalScreen.Bounds != maximizedScreen.Bounds)
            position += maximizedScreen.Bounds.Position - normalScreen.Bounds.Position;

        return new(position.X, position.Y, size.Width, size.Height, window.WindowState,
            FloatingMonitorPlacement.Capture(window, position));
    }

    public async Task RestoreAsync(Snapshot saved)
    {
        if (!double.IsFinite(saved.Width) || saved.Width <= 0 || !double.IsFinite(saved.Height) || saved.Height <= 0)
            return;

        var (position, size) = FloatingMonitorPlacement.Fit(new PixelPoint(saved.X, saved.Y),
            new Size(saved.Width, saved.Height), saved.Monitor, window.Screens);
        window.WindowState = WindowState.Normal;
        window.Position = position;
        window.Width = size.Width;
        window.Height = size.Height;
        normalBounds = (position, size);

        // The normal bounds place the window on the saved display before Windows applies the state.
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (window.IsVisible)
                window.WindowState = saved.State == WindowState.Minimized ? WindowState.Normal : saved.State;
        }, DispatcherPriority.Background);
    }

    private void TrackNormalBounds()
    {
        if (updatePending)
            return;

        updatePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            updatePending = false;
            if (window.WindowState == WindowState.Normal && window.ClientSize.Width > 0 && window.ClientSize.Height > 0)
                normalBounds = (window.Position, window.ClientSize);
        }, DispatcherPriority.Background);
    }

    internal sealed record Snapshot(int X, int Y, double Width, double Height, WindowState State,
        FloatingMonitorPlacement? Monitor);
}
