using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;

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
        var (gaps, portfolio) = CreateDefaultLayout();
        ApplyWorkspace(gaps, portfolio, portfolioSelected: false);
        RestoreLayoutItem.IsEnabled = File.Exists(LayoutFile);
        Closing += (_, _) => workspaceFactory.ShuttingDown = true;
    }

    private static (IRootDock Gaps, IRootDock Portfolio) CreateDefaultLayout()
    {
        var factory = new Factory();
        var references = MakeDock("References");
        references.Proportion = 0.23;
        var rankings = Split(Orientation.Vertical,
            Split(Orientation.Horizontal, MakeDock("AuctionUp"), MakeDock("AuctionDown")),
            Split(Orientation.Horizontal, MakeDock("MarketUp"), MakeDock("MarketDown")));
        rankings.Proportion = 0.77;
        return (MakeRoot("Gaps", Split(Orientation.Horizontal, references, rankings)),
            MakeRoot("PortfolioWorkspace", MakeDock("Portfolio")));

        IRootDock MakeRoot(string id, IDockable content)
        {
            var root = factory.CreateRootDock();
            root.Id = id;
            root.Title = id == "Gaps" ? "Gaps" : "Carteira IBOV";
            root.VisibleDockables = factory.CreateList(content);
            root.ActiveDockable = content;
            return root;
        }

        DocumentDock MakeDock(string id)
        {
            var panel = new Document { Id = id };
            return new DocumentDock
            {
                Id = id + "Dock",
                VisibleDockables = factory.CreateList<IDockable>(panel),
                ActiveDockable = panel,
                CanCreateDocument = false,
            };
        }

        ProportionalDock Split(Orientation orientation, IDockable first, IDockable second) => new()
        {
            Orientation = orientation,
            VisibleDockables = factory.CreateList(first, new ProportionalDockSplitter(), second),
        };
    }

    private void ApplyWorkspace(IRootDock gaps, IRootDock portfolio, bool portfolioSelected)
    {
        var panels = FindPanels(gaps, includeWindows: true)
            .Concat(FindPanels(portfolio, includeWindows: true)).ToArray();
        if (panels.Length != panelContents.Count ||
            !panels.Select(panel => panel.Id).ToHashSet().SetEquals(panelContents.Keys))
            throw new InvalidDataException("O layout salvo não contém os painéis esperados.");

        if (workspaceFactory is { } previous)
        {
            previous.ShuttingDown = true;
            foreach (var document in previous.Panels.Values)
                document.Content = null;
            previous.Gaps.ExitWindows.Execute(null);
            previous.Portfolio.ExitWindows.Execute(null);
            GapsHost.Content = null;
            PortfolioHost.Content = null;
        }

        foreach (var document in panels)
        {
            var (title, content) = panelContents[document.Id];
            document.Title = title;
            document.CanClose = false;
            document.Content = content;
        }

        workspaceFactory = new WorkspaceFactory(gaps, portfolio, panels.ToDictionary(panel => panel.Id));
        GapsHost.Content = CreateWorkspaceControl(gaps);
        PortfolioHost.Content = CreateWorkspaceControl(portfolio);
        MonitorTabs.SelectedIndex = portfolioSelected ? 1 : 0;

        DockControl CreateWorkspaceControl(IRootDock root)
        {
            var factory = workspaceFactory;
            var control = new DockControl
            {
                Factory = factory,
                InitializeFactory = true,
                HostWindowFactory = CreateFloatingWindow,
                Layout = root,
            };
            control.AttachedToVisualTree += (_, _) =>
            {
                var windowStates = root.Windows?.Select(window => (Window: window, State: window.WindowState)).ToArray();
                factory.InitLayout(root);
                if (windowStates != null)
                    foreach (var (window, state) in windowStates)
                        window.Host?.SetWindowState(state);
            };
            return control;
        }
    }

    private IHostWindow CreateFloatingWindow()
    {
        var host = new HostWindow { Title = "MarketMonitor", Topmost = Topmost };
        host.ContentTemplate = new FuncDataTemplate<IRootDock>((root, _) =>
        {
            var chrome = new Border { Child = new DockControl { Layout = root } };
            chrome.Bind(Border.MarginProperty, new ReflectionBinding(nameof(HostWindow.WindowDecorationMargin))
            {
                Source = host,
            });
            var frame = new Border { Child = chrome };
            frame.Bind(Border.MarginProperty, new ReflectionBinding(nameof(HostWindow.OffScreenMargin)) { Source = host });
            return frame;
        });
        return host;
    }

    private void ChangeMonitorTab(object? sender, SelectionChangedEventArgs args)
    {
        if (GapsHost == null || PortfolioHost == null)
            return;

        bool portfolioSelected = MonitorTabs.SelectedIndex == 1;
        GapsHost.IsVisible = !portfolioSelected;
        PortfolioHost.IsVisible = portfolioSelected;
    }

    private void ShowMonitorPanel(object? sender, RoutedEventArgs args)
    {
        if (sender is not MenuItem { Tag: string id })
            return;

        if (id == "Gaps")
        {
            MonitorTabs.SelectedIndex = 0;
            return;
        }

        if (!workspaceFactory.Panels.TryGetValue(id, out var panel))
            return;

        var root = workspaceFactory.FindRoot(panel, _ => true);
        if (root?.Window?.Host is Window floating)
        {
            if (floating.WindowState == WindowState.Minimized)
                floating.WindowState = WindowState.Normal;
            floating.Activate();
        }
        else
        {
            MonitorTabs.SelectedIndex = ReferenceEquals(root, workspaceFactory.Portfolio) ? 1 : 0;
        }
        workspaceFactory.SetActiveDockable(panel);
    }

    private async void SaveWorkspace(object? sender, RoutedEventArgs args)
    {
        if (changingLayout)
            return;

        changingLayout = true;
        try
        {
            var gaps = WorkspaceLayout.Capture(workspaceFactory.Gaps);
            var portfolio = WorkspaceLayout.Capture(workspaceFactory.Portfolio);
            var snapshot = new WorkspaceSnapshot(gaps, portfolio, MonitorTabs.SelectedIndex == 1);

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
            var snapshot = JsonSerializer.Deserialize<WorkspaceSnapshot>(await File.ReadAllTextAsync(LayoutFile))
                ?? throw new InvalidDataException("O arquivo de layout está vazio.");
            if (snapshot.Gaps == null || snapshot.Portfolio == null)
                throw new InvalidDataException("O arquivo não contém as duas áreas de trabalho.");
            var factory = new Factory();
            var gaps = snapshot.Gaps.Restore(factory);
            var portfolio = snapshot.Portfolio.Restore(factory);
            if (!closed)
                ApplyWorkspace(gaps, portfolio, snapshot.PortfolioSelected);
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
        if (changingLayout)
            return;

        var (gaps, portfolio) = CreateDefaultLayout();
        ApplyWorkspace(gaps, portfolio, portfolioSelected: false);
    }

    private static bool IsLayoutError(Exception ex) => ex is
        IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException;

    private sealed record WorkspaceSnapshot(WorkspaceLayout Gaps, WorkspaceLayout Portfolio, bool PortfolioSelected);

    private static IEnumerable<Document> FindPanels(IDock dock, bool includeWindows = false)
    {
        if (dock.VisibleDockables is { } children)
        {
            foreach (var child in children)
            {
                if (child is Document panel)
                    yield return panel;
                else if (child is IDock nested)
                    foreach (var childPanel in FindPanels(nested, includeWindows))
                        yield return childPanel;
            }
        }

        if (includeWindows && dock is IRootDock { Windows: { } windows })
            foreach (var window in windows)
                if (window.Layout is { } layout)
                    foreach (var panel in FindPanels(layout, includeWindows))
                        yield return panel;
    }

    private sealed class WorkspaceFactory(
        IRootDock gaps, IRootDock portfolio, Dictionary<string, Document> panels) : Factory
    {
        public IRootDock Gaps { get; } = gaps;
        public IRootDock Portfolio { get; } = portfolio;
        public Dictionary<string, Document> Panels { get; } = panels;
        public bool ShuttingDown { get; set; }

        public override bool OnWindowClosing(IDockWindow? window)
        {
            if (ShuttingDown || window?.Layout is not { } layout)
                return base.OnWindowClosing(window);

            var documents = FindPanels(layout).ToArray();
            if (documents.Length == 0)
                return base.OnWindowClosing(window);

            // Moving the last tab closes the empty host. Run outside its native close event.
            Dispatcher.UIThread.Post(() =>
            {
                if (ShuttingDown)
                    return;

                foreach (var panel in documents)
                {
                    if (panel.Owner is not IDock source || FindRoot(panel, _ => true) != layout)
                        continue;

                    var root = panel.Id == "Portfolio" ? Portfolio : Gaps;
                    var target = FindPanels(root).FirstOrDefault()?.Owner as IDocumentDock;
                    if (target == null)
                    {
                        target = CreateDocumentDock();
                        target.CanCreateDocument = false;
                        AddDockable(root, target);
                        root.ActiveDockable = target;
                    }
                    MoveDockable(source, target, panel, target.VisibleDockables?.LastOrDefault());
                }
            });
            return false;
        }
    }
}
