using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using MarketMonitorUI.Components.DockableTools;
using MarketMonitorUI.Components;

namespace MarketMonitorUI;

internal sealed record WorkspaceLayout(
    string Id, string Title, WorkspaceLayout.LayoutItems Items, WorkspaceLayout.FloatingLayout[] Windows)
{
    public static WorkspaceLayout Capture(IRootDock root) => new(
        root.Id, root.Title, LayoutItems.Capture(root),
        root.Windows?.Select(FloatingLayout.Capture).ToArray() ?? []);

    public IRootDock Restore(Factory factory)
    {
        if (Items == null || Windows == null)
            throw new InvalidDataException("Área de trabalho sem informações de layout.");

        var root = factory.CreateRootDock();
        root.Id = Id;
        root.Title = Title;
        Items.Restore(root, factory);
        root.Windows = factory.CreateList(Windows.Select(window => window.Restore(factory)).ToArray());
        return root;
    }

    internal sealed record FloatingLayout(
        WorkspaceLayout Layout, double X, double Y, double Width, double Height, DockWindowState State, string? CustomTitle = null)
    {
        public static FloatingLayout Capture(IDockWindow window)
        {
            window.Save();
            if (window.Layout is not IRootDock root)
                throw new InvalidDataException("Janela flutuante sem área de trabalho.");

            return new(WorkspaceLayout.Capture(root), window.X, window.Y, window.Width, window.Height, window.WindowState,
                (window as MonitorDockWindow)?.CustomTitle);
        }

        public IDockWindow Restore(Factory factory)
        {
            if (Layout == null || Width <= 0 || Height <= 0)
                throw new InvalidDataException("Janela flutuante com dimensões ou layout inválidos.");

            var window = new MonitorDockWindow { CustomTitle = CustomTitle };
            if (!string.IsNullOrWhiteSpace(CustomTitle))
                window.Title = CustomTitle;
            window.Id = nameof(IDockWindow);
            var root = Layout.Restore(factory);
            root.Window = window;
            window.Layout = root;
            window.X = X;
            window.Y = Y;
            window.Width = Width;
            window.Height = Height;
            window.WindowState = State;
            return window;
        }
    }

    internal sealed record LayoutItems(LayoutNode[] Children, int ActiveIndex)
    {
        public static LayoutItems Capture(IDock dock)
        {
            var children = dock.VisibleDockables;
            return new(children?.Select(LayoutNode.Capture).ToArray() ?? [],
                dock.ActiveDockable is { } active ? children?.IndexOf(active) ?? -1 : -1);
        }

        public void Restore(IDock dock, Factory factory)
        {
            if (Children == null || Children.Any(child => child == null))
                throw new InvalidDataException("Grupo de painéis incompleto.");

            var children = Children.Select(child => child.Restore(factory)).ToArray();
            dock.VisibleDockables = factory.CreateList(children);
            dock.ActiveDockable = ActiveIndex >= 0 && ActiveIndex < children.Length
                ? children[ActiveIndex] : children.FirstOrDefault(child => child is not IProportionalDockSplitter);
        }
    }

    internal enum NodeKind { Panel, Tabs, Split, Divider, Group }

    internal sealed record LayoutNode(
        NodeKind Kind, string Id, double? Proportion, Orientation Orientation, LayoutItems? Items, string? Title = null)
    {
        public static LayoutNode Capture(IDockable node) => new(
            node switch
            {
                WorkspaceGroup => NodeKind.Group,
                Document => NodeKind.Panel,
                IDocumentDock => NodeKind.Tabs,
                IProportionalDock => NodeKind.Split,
                IProportionalDockSplitter => NodeKind.Divider,
                _ => throw new InvalidDataException("O layout contém um tipo de painel desconhecido."),
            },
            node.Id, double.IsFinite(node.Proportion) ? node.Proportion : null,
            node is IProportionalDock split ? split.Orientation : Orientation.Horizontal,
            node is IDock dock ? LayoutItems.Capture(dock) : null,
            node is IDocument ? node.Title : null);

        public IDockable Restore(Factory factory)
        {
            IDockable node = Kind switch
            {
                NodeKind.Panel => new Document(),
                NodeKind.Tabs => new DocumentDock { CanCreateDocument = false },
                NodeKind.Split => new ProportionalDock { Orientation = Orientation },
                NodeKind.Divider => new ProportionalDockSplitter(),
                NodeKind.Group => new WorkspaceGroup { Orientation = Orientation },
                _ => throw new InvalidDataException("O layout contém um tipo de painel desconhecido."),
            };
            node.Id = Id;
            if (node is IDocument)
                node.Title = Title ?? "";
            if (Proportion.HasValue)
                node.Proportion = Proportion.Value;
            if (node is IDock dock)
                (Items ?? throw new InvalidDataException("Grupo de painéis sem conteúdo.")).Restore(dock, factory);
            return node;
        }
    }
}
