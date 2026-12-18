using Dock.Model.Avalonia.Core;

namespace MarketMonitorUI.Components;

internal sealed class MonitorDockWindow : DockWindow
{
    public string? CustomTitle { get; set; }
    public FloatingMonitorPlacement? MonitorPlacement { get; set; }
}
