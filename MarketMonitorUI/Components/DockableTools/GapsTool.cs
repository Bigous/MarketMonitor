using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace MarketMonitorUI.Components.DockableTools;

internal static class GapsTool
{
    public static WorkspaceGroup Create(Factory factory)
    {
        var references = Pane("References");
        references.Proportion = 0.23;
        var rankings = Split(Orientation.Vertical,
            Split(Orientation.Horizontal, Pane("AuctionUp"), Pane("AuctionDown")),
            Split(Orientation.Horizontal, Pane("MarketUp"), Pane("MarketDown")));
        rankings.Proportion = 0.77;

        return new WorkspaceGroup
        {
            Id = "Gaps",
            Orientation = Orientation.Horizontal,
            VisibleDockables = factory.CreateList<IDockable>(references, new ProportionalDockSplitter(), rankings),
        };

        DocumentDock Pane(string id)
        {
            var panel = new Document { Id = id };
            return new DocumentDock
            {
                Id = id + "Dock",
                CanCreateDocument = false,
                VisibleDockables = factory.CreateList<IDockable>(panel),
                ActiveDockable = panel,
            };
        }

        ProportionalDock Split(Orientation orientation, IDockable first, IDockable second) => new()
        {
            Orientation = orientation,
            VisibleDockables = factory.CreateList(first, new ProportionalDockSplitter(), second),
        };
    }
}
