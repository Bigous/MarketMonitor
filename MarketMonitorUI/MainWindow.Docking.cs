using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using MarketMonitorUI.Components.DockableTools;
using MarketMonitorUI.Components;
using static MarketMonitorUI.Components.DockTree;

namespace MarketMonitorUI;

public partial class MainWindow
{
    private static readonly string LayoutFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarketMonitor", "workspace-layout.json");
    private WorkspaceFactory workspaceFactory = null!;
    private bool changingLayout;

    private void InitializeWorkspace()
    {
        DockSettings.CloseFloatingWindowsOnMainWindowClose = true;
        ApplyWorkspace(CreateDefaultLayout());
        RestoreLayoutItem.IsEnabled = File.Exists(LayoutFile);
        Closing += (_, _) => workspaceFactory.ShuttingDown = true;
    }

    private static IRootDock CreateDefaultLayout()
    {
        var factory = new Factory();
        return MainRoot(factory, GapsTool.Create(factory), new Document { Id = "Portfolio" });
    }

    private static IRootDock MainRoot(Factory factory, params IDockable[] items)
    {
        var tabs = Tabs(factory, "MainTabs", items);
        tabs.IsCollapsable = false;
        var root = factory.CreateRootDock();
        root.Id = "Main";
        root.Title = "MarketMonitor";
        root.VisibleDockables = factory.CreateList<IDockable>(tabs);
        root.ActiveDockable = tabs;
        return root;
    }

    private static IDocumentDock Tabs(Factory factory, string id, params IDockable[] items)
    {
        var dock = factory.CreateDocumentDock();
        dock.Id = id;
        dock.CanCreateDocument = false;
        dock.VisibleDockables = factory.CreateList(items);
        dock.ActiveDockable = items.FirstOrDefault();
        return dock;
    }

    private void ApplyWorkspace(IRootDock layout)
    {
        var nodes = Descendants(layout, includeWindows: true).ToArray();
        var documents = nodes.OfType<Document>().ToArray();
        var groups = nodes.OfType<WorkspaceGroup>().ToArray();
        if (documents.Any(panel => !ToolCatalog.Contains(panel.Id)) ||
            documents.Cast<IDockable>().Concat(groups).Select(item => item.Id).Distinct().Count() != documents.Length + groups.Length ||
            groups.Any(group => group.Id is not ("Gaps" or "PortfolioGroup") &&
                group.Id?.StartsWith("Group-", StringComparison.Ordinal) != true))
            throw new InvalidDataException("O layout salvo não contém os painéis esperados.");

        if (workspaceFactory is { } previous)
        {
            previous.ShuttingDown = true;
            DisconnectTools();
            foreach (var document in previous.Panels.Values.OfType<Document>())
                document.Content = null;
            previous.Root.ExitWindows.Execute(null);
            WorkspaceHost.Content = null;
        }

        foreach (var panel in documents)
            InitializeTool(panel);
        foreach (var group in groups)
        {
            group.Title = string.IsNullOrWhiteSpace(group.Title) ? (group.Id switch
            {
                "Gaps" => "Gaps",
                "PortfolioGroup" => "Carteira IBOV",
                _ => "Grupo de painéis",
            }) : group.Title;
            group.IsCollapsable = false;
            group.CanClose = false;
        }
        foreach (var tabs in Descendants(layout).OfType<IDocumentDock>().Where(dock => dock.Id == "MainTabs"))
            tabs.IsCollapsable = false;

        var factory = new WorkspaceFactory(layout, documents.Cast<IDockable>().Concat(groups).ToDictionary(panel => panel.Id))
        {
            DefaultHostWindowLocator = CreateFloatingWindow,
            HostWindowLocator = new() { [nameof(IDockWindow)] = CreateFloatingWindow },
        };
        workspaceFactory = factory;
        var control = new DockControl
        {
            Factory = factory,
            InitializeFactory = true,
            HostWindowFactory = CreateFloatingWindow,
            Layout = layout,
        };
        bool initialized = false;
        control.AttachedToVisualTree += (_, _) =>
        {
            if (initialized)
                return;
            initialized = true;
            var windowStates = layout.Windows?.Select(window => (Window: window, State: window.WindowState)).ToArray();
            factory.InitLayout(layout);
            if (windowStates != null)
                foreach (var (window, state) in windowStates)
                    window.Host?.SetWindowState(state);
        };
        DockRename.Attach(control);
        WorkspaceHost.Content = control;
        Refresh();
    }

    private IHostWindow CreateFloatingWindow() => FloatingDockWindow.Create(Topmost);

    private void CreateMonitorPanel(object? sender, RoutedEventArgs args)
    {
        if (sender is not MenuItem { Tag: string kind } || !ToolCatalog.Contains(kind))
            return;

        var panel = new Document { Id = $"{kind}:{Guid.NewGuid():N}" };
        InitializeTool(panel);
        workspaceFactory.Panels.Add(panel.Id, panel);
        var target = workspaceFactory.GetMainTabs();
        workspaceFactory.AddDockable(target, panel);
        workspaceFactory.SetActiveDockable(panel);
        Refresh();
    }

    private void InitializeTool(Document panel)
    {
        var (title, content) = ToolCatalog.Create(panel.Id);
        if (string.IsNullOrWhiteSpace(panel.Title))
            panel.Title = title;
        panel.Content = content;
        panel.CanClose = false;
        if (tracker is { } model)
            LoadTool(content, model);
    }

    private async void SaveWorkspace(object? sender, RoutedEventArgs args)
    {
        if (changingLayout)
            return;

        changingLayout = true;
        try
        {
            var columns = workspaceFactory.Panels.Values.OfType<Document>()
                .Where(panel => GetToolGrid(panel) != null)
                .ToDictionary(panel => panel.Id, panel => GetToolGrid(panel)!.CaptureLayout());
            var snapshot = new WorkspaceSnapshot(WorkspaceLayout.Capture(workspaceFactory.Root), columns, Topmost);
            Directory.CreateDirectory(Path.GetDirectoryName(LayoutFile)!);
            var temporaryFile = LayoutFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporaryFile, JsonSerializer.Serialize(snapshot));
                File.Move(temporaryFile, LayoutFile, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryFile);
            }
            RestoreLayoutItem.IsEnabled = true;
            Status.Text = "Layout salvo.";
        }
        catch (Exception ex) when (IsLayoutError(ex))
        {
            await ShowMessageAsync("Layout", $"Não foi possível salvar o layout.\n{ex.Message}", this);
        }
        finally
        {
            changingLayout = false;
        }
    }

    private async void RestoreWorkspace(object? sender, RoutedEventArgs args) => await LoadWorkspaceAsync();

    private async Task LoadWorkspaceAsync()
    {
        if (changingLayout)
            return;

        changingLayout = true;
        try
        {
            var json = await File.ReadAllTextAsync(LayoutFile);
            var factory = new Factory();
            var snapshot = JsonSerializer.Deserialize<WorkspaceSnapshot>(json);
            var layout = snapshot?.Layout?.Restore(factory) ?? RestoreLegacyLayout(json, factory);
            if (closed)
                return;

            ApplyWorkspace(layout);
            if (snapshot?.Columns is { } columns)
                foreach (var panel in workspaceFactory.Panels.Values.OfType<Document>())
                    if (columns.TryGetValue(panel.Id, out var saved) && saved != null)
                        GetToolGrid(panel)?.RestoreLayout(saved);
            if (snapshot?.AlwaysOnTop is { } topmost)
                SetTopmost(topmost);
        }
        catch (Exception ex) when (IsLayoutError(ex))
        {
            await ShowMessageAsync("Layout", $"Não foi possível restaurar o layout.\n{ex.Message}", this);
        }
        finally
        {
            changingLayout = false;
        }
    }

    private void ResetWorkspace(object? sender, RoutedEventArgs args)
    {
        if (!changingLayout)
            ApplyWorkspace(CreateDefaultLayout());
    }

    private static bool IsLayoutError(Exception ex) => ex is
        IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException;

    private sealed record WorkspaceSnapshot(WorkspaceLayout Layout,
        Dictionary<string, QuoteGrid.ColumnLayout[]>? Columns = null, bool? AlwaysOnTop = null);

    private static QuoteGrid? GetToolGrid(Document panel) => panel.Content switch
    {
        QuoteGrid grid => grid,
        PortfolioTool portfolio => portfolio.Quotes,
        _ => null,
    };

    private sealed class WorkspaceFactory(IRootDock root, Dictionary<string, IDockable> panels) : Factory, IDockDropPolicy
    {
        private readonly Dictionary<IDockWindow, (WorkspaceGroup Group, IDockable? Active, IDockable? Focused)> windowDrags = [];
        private readonly HashSet<IDockWindow> movingWindows = [];
        public IRootDock Root { get; } = root;
        public Dictionary<string, IDockable> Panels { get; } = panels;
        public bool ShuttingDown { get; set; }

        public bool CanDrop(IDockable source, IDockable target, DockOperation operation)
        {
            for (IDockable? owner = target; owner != null; owner = owner.Owner)
                if (ReferenceEquals(owner, source))
                    return false;
            return true;
        }

        public override IDocumentDock CreateDocumentDock()
        {
            var dock = base.CreateDocumentDock();
            dock.CanCreateDocument = false;
            return dock;
        }

        public override IDockWindow CreateDockWindow() => new MonitorDockWindow();

        public override bool OnWindowMoveDragBegin(IDockWindow? window)
        {
            if (!base.OnWindowMoveDragBegin(window))
                return false;

            if (window == null || !movingWindows.Add(window))
                return true;

            if (window.Layout is not IRootDock layout ||
                layout.VisibleDockables is not { Count: > 0 } content ||
                content is [IDocumentDock { VisibleDockables.Count: 1 }])
                return true;

            // Treat a full window drag as one movable node, including any nested splits.
            var group = new WorkspaceGroup
            {
                Id = $"Group-{Guid.NewGuid():N}",
                Title = (window as MonitorDockWindow)?.CustomTitle ?? "Grupo de painéis",
                Orientation = Orientation.Horizontal,
                CanClose = false,
                IsCollapsable = false,
                VisibleDockables = content,
                ActiveDockable = layout.ActiveDockable,
            };
            windowDrags[window] = (group, layout.ActiveDockable, layout.FocusedDockable);
            layout.VisibleDockables = CreateList<IDockable>(group);
            InitDockable(group, layout);
            layout.ActiveDockable = group;
            layout.FocusedDockable = group;
            return true;
        }

        public override void OnWindowMoveDragEnd(IDockWindow? window)
        {
            if (window != null)
                movingWindows.Remove(window);
            if (window != null && windowDrags.Remove(window, out var drag) && window.Layout is IRootDock layout &&
                ReferenceEquals(drag.Group.Owner, layout) && layout.VisibleDockables?.Contains(drag.Group) == true)
            {
                // A move on the desktop leaves the original window structure in place.
                layout.VisibleDockables = drag.Group.VisibleDockables;
                drag.Group.VisibleDockables = null;
                InitDockable(layout, layout.Owner);
                layout.ActiveDockable = drag.Active;
                layout.FocusedDockable = drag.Focused;
            }
            base.OnWindowMoveDragEnd(window);
        }

        public override void OnWindowClosed(IDockWindow? window)
        {
            if (window != null)
            {
                movingWindows.Remove(window);
                windowDrags.Remove(window);
            }
            base.OnWindowClosed(window);
        }

        public override void MoveDockable(IDock sourceDock, IDock targetDock, IDockable sourceDockable, IDockable? targetDockable)
        {
            if (movingWindows.Count != 0 && FindRoot(sourceDock, _ => true) is { } sourceRoot &&
                movingWindows.Any(window => ReferenceEquals(window.Layout, sourceRoot)))
            {
                // A window dropped into the highlighted group joins its tab strip.
                // Edge splits use a new, unattached target dock and keep their native behavior.
                for (IDockable? ancestor = targetDock; ancestor != null; ancestor = ancestor.Owner)
                {
                    if (ancestor is WorkspaceGroup { Owner: IDocumentDock groupTabs })
                    {
                        base.MoveDockable(sourceDock, groupTabs, sourceDockable, ancestor);
                        return;
                    }
                }
            }
            base.MoveDockable(sourceDock, targetDock, sourceDockable, targetDockable);
        }

        public override bool OnWindowClosing(IDockWindow? window)
        {
            if (ShuttingDown || window?.Layout is not { } layout)
                return base.OnWindowClosing(window);

            var items = Descendants(layout, includeGroupContent: false).OfType<IDocument>().ToArray();
            if (items.Length == 0)
                return base.OnWindowClosing(window);

            Dispatcher.UIThread.Post(() =>
            {
                if (ShuttingDown)
                    return;

                foreach (var panel in items)
                    if (FindRoot(panel, _ => true) == layout)
                        ReturnToMain(panel);
            });
            return false;
        }

        public void ReturnToMain(IDockable panel)
        {
            if (panel.Owner is not IDock source)
                return;

            var target = GetMainTabs();
            MoveDockable(source, target, panel, target.VisibleDockables?.LastOrDefault());
            SetActiveDockable(panel);
        }

        public IDocumentDock GetMainTabs()
        {
            var target = Descendants(Root, includeGroupContent: false).OfType<IDocumentDock>()
                .FirstOrDefault(dock => dock.Id == "MainTabs")
                ?? Descendants(Root, includeGroupContent: false).OfType<IDocumentDock>().FirstOrDefault();
            if (target == null)
            {
                target = CreateDocumentDock();
                target.Id = "MainTabs";
                target.IsCollapsable = false;
                AddDockable(Root, target);
                Root.ActiveDockable = target;
            }
            return target;
        }
    }
}
