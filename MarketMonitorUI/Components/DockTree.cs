using Dock.Model.Controls;
using Dock.Model.Core;
using MarketMonitorUI.Components.DockableTools;

namespace MarketMonitorUI.Components;

internal static class DockTree
{
    public static IEnumerable<IDockable> Descendants(IDock dock, bool includeWindows = false, bool includeGroupContent = true)
    {
        if (dock.VisibleDockables is { } children)
        {
            foreach (var child in children)
            {
                yield return child;
                if (child is IDock nested && (includeGroupContent || child is not WorkspaceGroup))
                    foreach (var descendant in Descendants(nested, includeWindows, includeGroupContent))
                        yield return descendant;
            }
        }

        if (includeWindows && dock is IRootDock { Windows: { } windows })
            foreach (var window in windows)
                if (window.Layout is { } layout)
                    foreach (var descendant in Descendants(layout, includeWindows, includeGroupContent))
                        yield return descendant;
    }
}
