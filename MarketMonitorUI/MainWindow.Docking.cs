using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Orientation = Dock.Model.Core.Orientation;

namespace MarketMonitorUI;

public partial class MainWindow
{
    private static readonly string LayoutFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarketMonitor", "workspace-layout.json");
    private Dictionary<string, (string Title, Control Content)> panelContents = null!;
    private WorkspaceFactory workspaceFactory = null!;
    private bool changingLayout;

    private void InitializeWorkspace()
    {
        DockSettings.CloseFloatingWindowsOnMainWindowClose = true;
        panelContents = new()
        {
            ["References"] = ("Referências", ReferencesPanel),
            ["AuctionUp"] = ("Leilão · Valorização", AuctionUp),
            ["AuctionDown"] = ("Leilão · Desvalorização", AuctionDown),
            ["MarketUp"] = ("Mercado · Valorização", MarketUp),
            ["MarketDown"] = ("Mercado · Desvalorização", MarketDown),
            ["Portfolio"] = ("Carteira IBOV", PortfolioPanel),
        };
        PanelContents.Children.Clear();
        ApplyWorkspace(CreateDefaultLayout());
        RestoreLayoutItem.IsEnabled = File.Exists(LayoutFile);
        Closing += (_, _) => workspaceFactory.ShuttingDown = true;
    }

    private static IRootDock CreateDefaultLayout()
    {
        var factory = new Factory();
        var references = Tabs(factory, "ReferencesDock", new Document { Id = "References" });
        references.Proportion = 0.23;
        var rankings = Split(Orientation.Vertical,
            Split(Orientation.Horizontal, Panel("AuctionUp"), Panel("AuctionDown")),
            Split(Orientation.Horizontal, Panel("MarketUp"), Panel("MarketDown")));
        rankings.Proportion = 0.77;

        var gaps = new WorkspaceGroup
        {
            Id = "Gaps",
            Orientation = Orientation.Horizontal,
            VisibleDockables = factory.CreateList<IDockable>(references, new ProportionalDockSplitter(), rankings),
        };
        return MainRoot(factory, gaps, new Document { Id = "Portfolio" });

        IDocumentDock Panel(string id) => Tabs(factory, id + "Dock", new Document { Id = id });

        ProportionalDock Split(Orientation orientation, IDockable first, IDockable second) => new()
        {
            Orientation = orientation,
            VisibleDockables = factory.CreateList(first, new ProportionalDockSplitter(), second),
        };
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
        if (documents.Length != panelContents.Count ||
            !documents.Select(panel => panel.Id).ToHashSet().SetEquals(panelContents.Keys) ||
            groups.Count(group => group.Id == "Gaps") != 1 ||
            groups.Select(group => group.Id).Distinct().Count() != groups.Length ||
            groups.Any(group => group.Id is not ("Gaps" or "PortfolioGroup") &&
                group.Id?.StartsWith("Group-", StringComparison.Ordinal) != true))
            throw new InvalidDataException("O layout salvo não contém os painéis esperados.");

        if (workspaceFactory is { } previous)
        {
            previous.ShuttingDown = true;
            foreach (var document in previous.Panels.Values.OfType<Document>())
                document.Content = null;
            previous.Root.ExitWindows.Execute(null);
            WorkspaceHost.Content = null;
        }

        foreach (var panel in documents)
        {
            var (title, content) = panelContents[panel.Id];
            panel.Title = title;
            panel.Content = content;
            panel.CanClose = false;
        }
        foreach (var group in groups)
        {
            group.Title = group.Id switch
            {
                "Gaps" => "Gaps",
                "PortfolioGroup" => "Carteira IBOV",
                _ => "Grupo de painéis",
            };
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
        WorkspaceHost.Content = control;
    }

    private IHostWindow CreateFloatingWindow()
    {
        var host = new HostWindow
        {
            Title = "MarketMonitor",
            Topmost = Topmost,
            WindowDecorations = WindowDecorations.BorderOnly,
        };
        host.ContentTemplate = new FuncDataTemplate<IRootDock>((root, _) =>
        {
            if (root == null)
                return new Border();

            var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            title.Bind(TextBlock.TextProperty, new ReflectionBinding(nameof(Window.Title)) { Source = host });
            var caption = new Border
            {
                Name = "FloatingWindowCaption",
                Background = Brushes.Transparent,
                Padding = new Thickness(10, 0),
                Child = title,
            };
            caption.PointerPressed += (_, args) =>
            {
                if (!args.GetCurrentPoint(caption).Properties.IsLeftButtonPressed)
                    return;

                if (args.ClickCount == 2)
                {
                    ToggleMaximized();
                    args.Handled = true;
                }
                else
                {
                    args.Handled = host.TryBeginMoveDrag(args, WindowDragDockScope.FullWindow);
                }
            };
            var maximize = CaptionButton("□", "Maximizar", ToggleMaximized);
            host.PropertyChanged += (_, change) =>
            {
                if (change.Property != WindowStateProperty)
                    return;
                bool maximized = host.WindowState == WindowState.Maximized;
                maximize.Content = maximized ? "❐" : "□";
                AutomationProperties.SetName(maximize, maximized ? "Restaurar" : "Maximizar");
            };
            var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children =
                { CaptionButton("−", "Minimizar", () => host.WindowState = WindowState.Minimized), maximize,
                    CaptionButton("×", "Fechar", host.Close) } };
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { caption, buttons } };
            Grid.SetColumn(buttons, 1);

            var dock = new DockControl { Layout = root };
            var hideSingleTab = new MultiBinding
            {
                Bindings =
                {
                    new ReflectionBinding(nameof(ItemsControl.ItemCount)) { RelativeSource = new RelativeSource(RelativeSourceMode.Self) },
                    new ReflectionBinding("DataContext.Owner") { RelativeSource = new RelativeSource(RelativeSourceMode.Self) },
                },
                Converter = new FuncMultiValueConverter<object, bool>(values =>
                    values.ToArray() is not [1, var owner] || !ReferenceEquals(owner, root)),
            };
            var tabStyle = new Style(selector => selector.OfType<DocumentTabStrip>());
            tabStyle.Setters.Add(new Setter(IsVisibleProperty, hideSingleTab));
            dock.Styles.Add(tabStyle);

            void UpdateTitle()
            {
                var tabs = Descendants(root, includeGroupContent: false).OfType<IDocument>().ToArray();
                var focused = root.FocusedDockable;
                while (focused != null && !tabs.Contains(focused))
                    focused = focused.Owner;
                host.Title = (tabs.Length == 1 ? tabs[0] : focused)?.Title ?? "MarketMonitor";
            }

            if (root.Factory is { } factory)
            {
                void RefreshTitle() => Dispatcher.UIThread.Post(UpdateTitle);
                factory.DockableAdded += OnAdded;
                factory.DockableRemoved += OnRemoved;
                factory.ActiveDockableChanged += OnActive;
                host.Closed += (_, _) =>
                {
                    factory.DockableAdded -= OnAdded;
                    factory.DockableRemoved -= OnRemoved;
                    factory.ActiveDockableChanged -= OnActive;
                };
                void OnAdded(object? sender, Dock.Model.Core.Events.DockableAddedEventArgs args) => RefreshTitle();
                void OnRemoved(object? sender, Dock.Model.Core.Events.DockableRemovedEventArgs args) => RefreshTitle();
                void OnActive(object? sender, Dock.Model.Core.Events.ActiveDockableChangedEventArgs args) => RefreshTitle();
            }
            UpdateTitle();

            Grid.SetRow(dock, 1);
            var chrome = new Grid
            {
                RowDefinitions = new RowDefinitions("32,*"),
                Children = { header, dock },
            };
            chrome.Bind(Border.MarginProperty, new ReflectionBinding(nameof(HostWindow.WindowDecorationMargin)) { Source = host });
            var frame = new Border { Child = chrome };
            frame.Bind(Border.MarginProperty, new ReflectionBinding(nameof(HostWindow.OffScreenMargin)) { Source = host });
            return frame;

            void ToggleMaximized() => host.WindowState = host.WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
        });
        return host;

        static Button CaptionButton(string glyph, string label, Action action)
        {
            var button = new Button
            {
                Content = glyph,
                Width = 44,
                Height = 32,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
            };
            AutomationProperties.SetName(button, label);
            ToolTip.SetTip(button, label);
            button.Click += (_, _) => action();
            return button;
        }
    }

    private void ToggleWorkspaceWindow(object? sender, RoutedEventArgs args)
    {
        if (sender is not MenuItem { Tag: string id })
            return;

        if (id == "Portfolio" && workspaceFactory.Panels.ContainsKey("PortfolioGroup"))
            id = "PortfolioGroup";
        if (!workspaceFactory.Panels.TryGetValue(id, out var panel))
            return;

        var root = workspaceFactory.FindRoot(panel, _ => true);
        if (ReferenceEquals(root, workspaceFactory.Root))
            workspaceFactory.FloatDockable(panel);
        else
            workspaceFactory.ReturnToMain(panel);
    }

    private void ShowMonitorPanel(object? sender, RoutedEventArgs args)
    {
        if (sender is not MenuItem { Tag: string id } || !workspaceFactory.Panels.TryGetValue(id, out var panel))
            return;

        var owners = new Stack<IDockable>();
        for (IDockable? current = panel; current?.Owner is IDock; current = current.Owner)
            if (current.Owner is IDocumentDock)
                owners.Push(current);
        while (owners.TryPop(out var tab))
            workspaceFactory.SetActiveDockable(tab);

        if (workspaceFactory.FindRoot(panel, _ => true)?.Window?.Host is Window floating)
        {
            if (floating.WindowState == WindowState.Minimized)
                floating.WindowState = WindowState.Normal;
            floating.Activate();
        }
    }

    private async void SaveWorkspace(object? sender, RoutedEventArgs args)
    {
        if (changingLayout)
            return;

        changingLayout = true;
        try
        {
            var snapshot = new WorkspaceSnapshot(WorkspaceLayout.Capture(workspaceFactory.Root));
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
            if (!closed)
                ApplyWorkspace(layout);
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

    private sealed record WorkspaceSnapshot(WorkspaceLayout Layout);

    private static IEnumerable<IDockable> Descendants(IDock dock, bool includeWindows = false, bool includeGroupContent = true)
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
                Title = "Grupo de painéis",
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
            MoveDockable(source, target, panel, target.VisibleDockables?.LastOrDefault());
            SetActiveDockable(panel);
        }
    }
}
