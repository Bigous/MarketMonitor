using System.Text.Json.Serialization;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using MarketMonitorUI.DockableTools;
using MarketMonitorUI.Components;
using static MarketMonitorUI.Components.DockTree;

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
        WorkspaceLayout Layout, double X, double Y, double Width, double Height, DockWindowState State,
        string? CustomTitle = null, FloatingMonitorPlacement? MonitorPlacement = null)
    {
        public static FloatingLayout Capture(IDockWindow window)
        {
            window.Save();
            if (window.Layout is not IRootDock root)
                throw new InvalidDataException("Janela flutuante sem área de trabalho.");

            return new(WorkspaceLayout.Capture(root), window.X, window.Y, window.Width, window.Height, window.WindowState,
                (window as MonitorDockWindow)?.CustomTitle, FloatingMonitorPlacement.Capture(window));
        }

        public IDockWindow Restore(Factory factory)
        {
            if (Layout == null || !double.IsFinite(X) || !double.IsFinite(Y) ||
                !double.IsFinite(Width) || Width <= 0 || !double.IsFinite(Height) || Height <= 0)
                throw new InvalidDataException("Janela flutuante com dimensões ou layout inválidos.");

            var window = new MonitorDockWindow { CustomTitle = CustomTitle, MonitorPlacement = MonitorPlacement };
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

    internal sealed record LayoutItems(LayoutNode[] Children, int ActiveIndex, string? FocusedId = null)
    {
        public static LayoutItems Capture(IDock dock)
        {
            var children = dock.VisibleDockables;
            return new(children?.Select(LayoutNode.Capture).ToArray() ?? [],
                dock.ActiveDockable is { } active ? children?.IndexOf(active) ?? -1 : -1,
                (dock.FocusedDockable as IDocument)?.Id);
        }

        public void Restore(IDock dock, Factory factory)
        {
            if (Children == null || Children.Any(child => child == null))
                throw new InvalidDataException("Grupo de painéis incompleto.");

            var children = Children.Select(child => child.Restore(factory)).ToArray();
            dock.VisibleDockables = factory.CreateList(children);
            dock.ActiveDockable = ActiveIndex >= 0 && ActiveIndex < children.Length
                ? children[ActiveIndex] : children.FirstOrDefault(child => child is not IProportionalDockSplitter);
            dock.FocusedDockable = Descendants(dock).OfType<IDocument>().FirstOrDefault(item => item.Id == FocusedId)
                ?? ActiveDocument(dock);
        }

        private static IDocument? ActiveDocument(IDock dock)
        {
            for (var active = dock.ActiveDockable; active != null; active = (active as IDock)?.ActiveDockable)
                if (active is IDocument document)
                    return document;
            return Descendants(dock).OfType<IDocument>().FirstOrDefault();
        }
    }

    internal enum NodeKind { Panel, Tabs, Split, Divider, Group }

    internal sealed record LayoutNode(
        [property: JsonConverter(typeof(JsonStringEnumConverter<NodeKind>))] NodeKind Kind,
        string Id, double? Proportion,
        [property: JsonConverter(typeof(JsonStringEnumConverter<Orientation>))] Orientation Orientation,
        LayoutItems? Items, string? Title = null)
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
            if (node is IDock dock && Kind is NodeKind.Tabs or NodeKind.Split or NodeKind.Group)
                (Items ?? throw new InvalidDataException("Grupo de painéis sem conteúdo.")).Restore(dock, factory);
            return node;
        }
    }
}
