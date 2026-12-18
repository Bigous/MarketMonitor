using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using MarketMonitorUI.DockableTools;
using MarketMonitorUI.Components;
using static MarketMonitorUI.Components.DockTree;

namespace MarketMonitorUI;

public partial class MainWindow
{
    private static readonly string LayoutFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarketMonitor", "workspace-layout.json");
    private static readonly string DefaultLayoutFile = Path.Combine(
        Path.GetDirectoryName(typeof(MainWindow).Assembly.Location)!, "Layouts", "default.json");
    private static readonly FilePickerFileType LayoutFileType = new("Layout do MarketMonitor") { Patterns = ["*.json"] };
    private WorkspaceFactory workspaceFactory = null!;
    private bool changingLayout;
    private string? defaultLayoutError;

    private void InitializeWorkspace()
    {
        DockSettings.CloseFloatingWindowsOnMainWindowClose = true;
        foreach (var (id, title, icon) in ToolCatalog.MenuEntries)
        {
            var item = new MenuItem { Header = title, Tag = id, Icon = WindowCaption.CreateIcon(icon, 16) };
            item.Click += CreateMonitorPanel;
            PanelsMenu.Items.Add(item);

            var button = WindowCaption.CreateButton("", title, () => OpenMonitorPanel(id));
            button.Width = 32;
            button.Content = WindowCaption.CreateIcon(icon, 16);
            ToolRailButtons.Children.Add(button);
        }
        try
        {
            ApplyWorkspace(ReadDefaultLayout());
        }
        catch (Exception ex) when (IsLayoutError(ex))
        {
            ApplyWorkspace(MainRoot(new Factory()));
            defaultLayoutError = ex.Message;
        }
        RestoreLayoutItem.IsEnabled = File.Exists(LayoutFile);
        Closing += (_, _) => workspaceFactory.ShuttingDown = true;
    }

    private static IRootDock ReadDefaultLayout()
    {
        using var stream = File.OpenRead(DefaultLayoutFile);
        var snapshot = JsonSerializer.Deserialize<WorkspaceSnapshot>(stream);
        return snapshot?.Layout?.Restore(new Factory())
            ?? throw new InvalidDataException("O arquivo padrão não contém um layout.");
    }

    private static IRootDock MainRoot(Factory factory, params IDockable[] items)
    {
        var tabs = Tabs(factory, "MainTabs", items);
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
        }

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
            if (windowStates != null)
                foreach (var (window, _) in windowStates)
                    FloatingMonitorPlacement.Restore(window, Screens);
            factory.InitLayout(layout);
            factory.CollapseEmptyPanes();
            if (windowStates != null)
                foreach (var (window, state) in windowStates)
                    window.Host?.SetWindowState(state);
        };
        DockRename.Attach(control);
        WorkspaceHost.Content = control;
        Refresh();
    }

    private IHostWindow CreateFloatingWindow() => FloatingDockWindow.Create(Topmost, workspaceFactory.PruneClosedTools);

    private void CreateMonitorPanel(object? sender, RoutedEventArgs args)
    {
        if (sender is not MenuItem { Tag: string kind } || !ToolCatalog.Contains(kind))
            return;

        OpenMonitorPanel(kind);
    }

    private void OpenMonitorPanel(string kind)
    {
        var panel = new Document { Id = $"{kind}:{Guid.NewGuid():N}" };
        InitializeTool(panel);
        workspaceFactory.Panels.Add(panel.Id, panel);
        var target = workspaceFactory.GetMainTabs();
        workspaceFactory.AddDockable(target, panel);
        workspaceFactory.FloatDockable(panel);
        Refresh();
    }

    private void InitializeTool(Document panel)
    {
        var (title, content) = ToolCatalog.Create(panel.Id);
        if (string.IsNullOrWhiteSpace(panel.Title))
            panel.Title = title;
        panel.Content = content;
        panel.CanClose = true;
        if (tracker is { } model)
            LoadTool(content, model);
    }

    private async void SaveWorkspace(object? sender, RoutedEventArgs args) => await SaveWorkspaceAsync(LayoutFile);

    private async void ExportWorkspace(object? sender, RoutedEventArgs args)
    {
        if (changingLayout)
            return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar layout",
            SuggestedFileName = "MarketMonitor-layout.json",
            DefaultExtension = "json",
            FileTypeChoices = [LayoutFileType],
            ShowOverwritePrompt = true,
        });
        if (file?.TryGetLocalPath() is { } path)
            await SaveWorkspaceAsync(path);
    }

    private async void ImportWorkspace(object? sender, RoutedEventArgs args)
    {
        if (changingLayout)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar layout",
            AllowMultiple = false,
            FileTypeFilter = [LayoutFileType],
        });
        if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
            await LoadWorkspaceAsync(path);
    }

    private async Task SaveWorkspaceAsync(string path)
    {
        if (changingLayout)
            return;

        changingLayout = true;
        try
        {
            var columns = workspaceFactory.Panels.Values.OfType<Document>()
                .Where(panel => GetToolGrid(panel) != null)
                .ToDictionary(panel => panel.Id, panel => GetToolGrid(panel)!.CaptureLayout());
            var snapshot = new WorkspaceSnapshot(WorkspaceLayout.Capture(workspaceFactory.Root), columns, Topmost, mainPlacement.Capture(), ToolRail.IsVisible, LightThemeItem.IsChecked ? "Light" : "Dark");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporaryFile = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporaryFile, JsonSerializer.Serialize(snapshot));
                File.Move(temporaryFile, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryFile);
            }
            RestoreLayoutItem.IsEnabled = File.Exists(LayoutFile);
            Status.Text = string.Equals(path, LayoutFile, StringComparison.OrdinalIgnoreCase)
                ? "Layout salvo." : "Layout exportado.";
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

    private Task LoadWorkspaceAsync() => LoadWorkspaceAsync(LayoutFile);

    private async Task LoadWorkspaceAsync(string path)
    {
        if (changingLayout)
            return;

        changingLayout = true;
        try
        {
            var json = await File.ReadAllTextAsync(path);
            var factory = new Factory();
            var snapshot = JsonSerializer.Deserialize<WorkspaceSnapshot>(json);
            var layout = snapshot?.Layout?.Restore(factory) ?? RestoreLegacyLayout(json, factory);
            if (closed)
                return;

            if (snapshot?.MainWindow is { } placement)
                await mainPlacement.RestoreAsync(placement);
            if (closed)
                return;

            ApplyWorkspace(layout);
            if (snapshot?.Columns is { } columns)
                foreach (var panel in workspaceFactory.Panels.Values.OfType<Document>())
                    if (columns.TryGetValue(panel.Id, out var saved) && saved != null)
                        GetToolGrid(panel)?.RestoreLayout(saved);
            if (snapshot?.AlwaysOnTop is { } topmost)
                SetTopmost(topmost);
            if (snapshot?.ToolRailVisible is { } toolRailVisible)
                ToolRail.IsVisible = toolRailVisible;
            if (snapshot?.Theme is { } theme)
                SetTheme(theme);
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

    private async void ResetWorkspace(object? sender, RoutedEventArgs args)
    {
        if (changingLayout)
            return;

        try
        {
            ApplyWorkspace(ReadDefaultLayout());
            ToolRail.IsVisible = true;
        }
        catch (Exception ex) when (IsLayoutError(ex))
        {
            await ShowMessageAsync("Layout", $"Não foi possível abrir o layout padrão.\n{ex.Message}", this);
        }
    }

    private void EmptyWorkspace(object? sender, RoutedEventArgs args)
    {
        if (!changingLayout)
            ApplyWorkspace(MainRoot(new Factory()));
    }

    private static bool IsLayoutError(Exception ex) => ex is
        InvalidDataException or IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException;

    private sealed record WorkspaceSnapshot(WorkspaceLayout Layout,
        Dictionary<string, QuoteGrid.ColumnLayout[]>? Columns = null, bool? AlwaysOnTop = null,
        MainWindowPlacement.Snapshot? MainWindow = null, bool? ToolRailVisible = null, string? Theme = null);

    private static QuoteGrid? GetToolGrid(Document panel) => panel.Content switch
    {
        QuoteGrid grid => grid,
        PortfolioTool portfolio => portfolio.Quotes,
        _ => null,
    };

    private sealed class WorkspaceFactory(IRootDock root, Dictionary<string, IDockable> panels)
        : Factory, IDockDropPolicy, IDockOperationObserver
    {
        private readonly Dictionary<IDockWindow, (WorkspaceGroup Group, IDockable? Active, IDockable? Focused)> windowDrags = [];
        private readonly HashSet<IDockWindow> movingWindows = [];
        private WorkspaceGroup? highlightedGroup;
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

        public override void InitDockable(IDockable dockable, IDockable? owner)
        {
            if (dockable is IDock and not IRootDock)
                dockable.IsCollapsable = true;
            if (dockable is WorkspaceGroup)
                dockable.CanClose = true;
            base.InitDockable(dockable, owner);
        }

        public override void CollapseDock(IDock dock)
        {
            base.CollapseDock(dock);
            if (!ShuttingDown && Root.VisibleDockables is null or { Count: 0 })
                EnsureDropTarget();
        }

        public override void RemoveDockable(IDockable dockable, bool collapse)
        {
            base.RemoveDockable(dockable, collapse);
            Dispatcher.UIThread.Post(PruneClosedTools, DispatcherPriority.Background);
        }

        public void CollapseEmptyPanes()
        {
            var empty = Descendants(Root, includeWindows: true).OfType<IDock>()
                .Where(dock => dock is not IRootDock && dock.VisibleDockables is null or { Count: 0 })
                .Reverse().ToArray();
            foreach (var dock in empty)
                if (dock.Owner is IDock owner && owner.VisibleDockables?.Contains(dock) == true)
                    CollapseDock(dock);
            EnsureDropTarget();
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
                CanClose = true,
                IsCollapsable = true,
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
            if (highlightedGroup is { Owner: IDocumentDock groupTabs } group &&
                FindRoot(sourceDock, _ => true) is { } sourceRoot &&
                movingWindows.Any(window => ReferenceEquals(window.Layout, sourceRoot)))
            {
                base.MoveDockable(sourceDock, groupTabs, sourceDockable, group);
                return;
            }
            base.MoveDockable(sourceDock, targetDock, sourceDockable, targetDockable);
        }

        public IDockOperationScope BeginDockOperation(IDockable source, IDockable target, DockOperation operation)
        {
            var previous = highlightedGroup;
            highlightedGroup = operation == DockOperation.Fill ? target as WorkspaceGroup : null;
            return new DropScope(() => highlightedGroup = previous);
        }

        private sealed class DropScope(Action restore) : IDockOperationScope
        {
            public void Complete() { }
            public void Dispose() => restore();
        }

        public void PruneClosedTools()
        {
            if (ShuttingDown)
                return;

            var openPanels = Descendants(Root, includeWindows: true).OfType<IDocument>().ToHashSet();
            foreach (var panel in Panels.Values.OfType<IDocument>().Where(panel => !openPanels.Contains(panel)).ToArray())
            {
                Panels.Remove(panel.Id);
                if (panel is not Document document)
                    continue;

                if (document.Content is ReferencesTool references)
                    references.Disconnect();
                document.Content = null;
            }
        }

        public IDocumentDock GetMainTabs() =>
            Descendants(Root, includeGroupContent: false).OfType<IDocumentDock>().FirstOrDefault()
            ?? CreateMainTabs();

        private void EnsureDropTarget()
        {
            if (Root.VisibleDockables is null or { Count: 0 })
                CreateMainTabs();
        }

        private IDocumentDock CreateMainTabs()
        {
            var target = CreateDocumentDock();
            target.Id = "MainTabs";
            AddDockable(Root, target);
            Root.ActiveDockable = target;
            return target;
        }
    }
}
