using Avalonia;
using Avalonia.Controls;
using Dock.Model.Core;

namespace MarketMonitorUI.Components;

internal sealed record FloatingMonitorPlacement(string? Name, int OriginX, int OriginY)
{
    public static FloatingMonitorPlacement? Capture(IDockWindow window)
    {
        if (window.Host is not Window host)
            return null;

        return Capture(host, new PixelPoint((int)window.X, (int)window.Y));
    }

    public static FloatingMonitorPlacement? Capture(Window host, PixelPoint position)
    {
        var screen = host.Screens.ScreenFromPoint(position) ?? host.Screens.ScreenFromWindow(host);
        return screen == null ? null : new(screen.DisplayName, screen.Bounds.X, screen.Bounds.Y);
    }

    public static void Restore(IDockWindow window, Screens screens)
    {
        var (position, size) = Fit(new PixelPoint((int)window.X, (int)window.Y), new Size(window.Width, window.Height),
            (window as MonitorDockWindow)?.MonitorPlacement, screens);
        window.X = position.X;
        window.Y = position.Y;
        window.Width = size.Width;
        window.Height = size.Height;
    }

    public static (PixelPoint Position, Size Size) Fit(PixelPoint position, Size size,
        FloatingMonitorPlacement? saved, Screens screens)
    {
        if (!string.IsNullOrWhiteSpace(saved?.Name))
        {
            var matches = screens.All.Where(screen => screen.DisplayName == saved.Name).ToArray();
            if (matches is [var screen])
                position += new PixelPoint(screen.Bounds.X - saved.OriginX, screen.Bounds.Y - saved.OriginY);
        }

        // Legacy snapshots contain desktop coordinates only.
        var destination = screens.All.FirstOrDefault(screen => screen.Bounds.Contains(position));
        bool recenter = destination == null;
        destination ??= screens.Primary ?? screens.All.FirstOrDefault();
        if (destination == null)
            return (position, size);

        var area = destination.WorkingArea;
        double scale = destination.Scaling;
        size = new Size(Math.Min(size.Width, area.Width / scale), Math.Min(size.Height, area.Height / scale));
        int pixelWidth = Math.Min(area.Width, (int)Math.Ceiling(size.Width * scale));
        int pixelHeight = Math.Min(area.Height, (int)Math.Ceiling(size.Height * scale));
        int x = recenter ? area.X + (area.Width - pixelWidth) / 2
            : Math.Clamp(position.X, area.X, area.Right - pixelWidth);
        int y = recenter ? area.Y + (area.Height - pixelHeight) / 2
            : Math.Clamp(position.Y, area.Y, area.Bottom - pixelHeight);
        return (new PixelPoint(x, y), size);
    }
}
