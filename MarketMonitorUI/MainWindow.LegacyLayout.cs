using System.Text.Json;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using MarketMonitorUI.Components.DockableTools;
using MarketMonitorUI.Components;

namespace MarketMonitorUI;

public partial class MainWindow
{
    private static IRootDock RestoreLegacyLayout(string json, Factory factory)
    {
        var snapshot = JsonSerializer.Deserialize<LegacyWorkspaceSnapshot>(json);
        if (snapshot?.Gaps == null || snapshot.Portfolio == null)
            throw new InvalidDataException("O arquivo não contém um layout de monitoramento.");

        var gaps = snapshot.Gaps.Restore(factory);
        var portfolio = snapshot.Portfolio.Restore(factory);
        var root = snapshot.Tabs?.Restore(factory) ?? RestoreLegacyTabs(snapshot, factory);
        ReplaceWorkspaceTabs(root);
        root.Windows ??= factory.CreateList<IDockWindow>();
        foreach (var window in (gaps.Windows ?? []).Concat(portfolio.Windows ?? []))
            root.Windows.Add(window);
        return root;

        void ReplaceWorkspaceTabs(IDock dock)
        {
            if (dock.VisibleDockables is { } children)
            {
                for (int index = 0; index < children.Count; index++)
                {
                    var child = children[index];
                    if (child is Document && child.Id is "Gaps" or "Portfolio")
                    {
                        var replacement = child.Id == "Gaps" ? MakeGroup("Gaps", gaps) : MakePortfolio();
                        replacement.Proportion = child.Proportion;
                        children[index] = replacement;
                        if (ReferenceEquals(dock.ActiveDockable, child))
                            dock.ActiveDockable = replacement;
                    }
                    else if (child is IDock nested)
                    {
                        ReplaceWorkspaceTabs(nested);
                    }
                }
            }

            if (dock is IRootDock { Windows: { } windows })
                foreach (var window in windows)
                    if (window.Layout is { } floating)
                        ReplaceWorkspaceTabs(floating);
        }

        IDockable MakePortfolio() =>
            portfolio.VisibleDockables is [IDocumentDock { VisibleDockables: [Document { Id: "Portfolio" } panel] }]
                ? panel : MakeGroup("PortfolioGroup", portfolio);

        static WorkspaceGroup MakeGroup(string id, IRootDock workspace) => new()
        {
            Id = id,
            Orientation = Orientation.Horizontal,
            VisibleDockables = workspace.VisibleDockables,
            ActiveDockable = workspace.ActiveDockable,
        };
    }

    private static IRootDock RestoreLegacyTabs(LegacyWorkspaceSnapshot snapshot, Factory factory)
    {
        var gaps = new Document { Id = "Gaps" };
        var portfolio = new Document { Id = "Portfolio" };
        var root = MainRoot(factory, gaps, portfolio);
        var tabs = (IDocumentDock)root.ActiveDockable!;
        tabs.ActiveDockable = snapshot.PortfolioSelected ? portfolio : gaps;
        Float(gaps, snapshot.GapsWindow);
        Float(portfolio, snapshot.PortfolioWindow);
        if (!tabs.VisibleDockables!.Contains(tabs.ActiveDockable!))
            tabs.ActiveDockable = tabs.VisibleDockables.FirstOrDefault();
        return root;

        void Float(Document panel, LegacyWindowPlacement? placement)
        {
            if (placement == null)
                return;

            tabs.VisibleDockables!.Remove(panel);
            var window = new MonitorDockWindow();
            window.Id = nameof(IDockWindow);
            window.Layout = MainRoot(factory, panel);
            window.X = placement.X;
            window.Y = placement.Y;
            window.Width = placement.Width;
            window.Height = placement.Height;
            window.WindowState = placement.Maximized ? DockWindowState.Maximized : DockWindowState.Normal;
            root.Windows ??= factory.CreateList<IDockWindow>();
            root.Windows.Add(window);
        }
    }

    private sealed record LegacyWorkspaceSnapshot(WorkspaceLayout Gaps, WorkspaceLayout Portfolio,
        bool PortfolioSelected, WorkspaceLayout? Tabs, LegacyWindowPlacement? GapsWindow, LegacyWindowPlacement? PortfolioWindow);

    private sealed record LegacyWindowPlacement(int X, int Y, double Width, double Height, bool Maximized);
}
