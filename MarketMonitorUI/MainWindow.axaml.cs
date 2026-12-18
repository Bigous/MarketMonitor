using Avalonia.Styling;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using BCJ.MetaTrader5;
using BCJ.Profit;
using BCJ.Quotes;
using MarketMonitorUI.Components;
using MarketMonitorUI.DockableTools;

namespace MarketMonitorUI;

public partial class MainWindow : Window
{
    private static readonly QuoteProviderRegistration[] Providers =
    [
        ProfitQuotes.Registration,
        MetaTraderQuoteProvider.Registration with
        {
            Create = () => new MetaTraderQuoteProvider(TimeSpan.FromMilliseconds(250)),
        },
    ];
    private RTDIbovStocks? tracker;
    private bool loading;
    private bool closed;
    private int refreshPending;
    private readonly MainWindowPlacement mainPlacement;

    public MainWindow()
    {
        InitializeComponent();
        MainCaptionButtons.Content = WindowCaption.Buttons(this);
        mainPlacement = new MainWindowPlacement(this);
        InitializeWorkspace();
        if (Design.IsDesignMode)
            return;

        Opened += async (_, _) =>
        {
            if (File.Exists(LayoutFile))
                await LoadWorkspaceAsync();
            else if (defaultLayoutError is { } error)
                await ShowMessageAsync("Layout", $"Não foi possível abrir o layout padrão.\n{error}", this);
            await LoadAsync();
        };
        Closed += (_, _) =>
        {
            closed = true;
            DisconnectTools();
            if (tracker != null)
            {
                tracker.AfterUpdate -= ScheduleRefresh;
                tracker.Dispose();
            }
        };
    }

    private void ChangeTheme(object? sender, RoutedEventArgs args)
    {
        if (sender is MenuItem { Tag: string theme })
            SetTheme(theme);
    }

    private void SetTheme(string theme)
    {
        bool light = theme == "Light";
        LightThemeItem.IsChecked = light;
        DarkThemeItem.IsChecked = !light;
        if (Application.Current is { } app)
            app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    private void MoveMainWindow(object? sender, PointerPressedEventArgs args)
    {
        if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (args.ClickCount == 2)
            WindowCaption.ToggleMaximized(this);
        else
            BeginMoveDrag(args);
        args.Handled = true;
    }

    private async Task LoadAsync()
    {
        if (loading || tracker != null)
            return;

        loading = true;
        RetryButton.IsVisible = false;
        Status.Text = "Verificando terminais de cotações…";
        try
        {
            var sources = QuoteSources.OpenTerminals(Providers);
            bool allowLaunch = sources == QuoteSource.None;
            if (allowLaunch)
                sources = await ChooseTerminalAsync();

            if (closed)
                return;
            if (sources == QuoteSource.None)
            {
                Status.Text = "Nenhuma fonte de cotações selecionada.";
                RetryButton.IsVisible = true;
                return;
            }

            Status.Text = "Carregando a carteira da B3 e as cotações…";
            var loaded = await RTDIbovStocks.LoadRTDIbovStocks(Providers, sources, allowLaunch);
            if (closed)
            {
                loaded.Dispose();
                return;
            }

            tracker = loaded;
            foreach (var tool in Tools())
                LoadTool(tool, loaded);
            CopyStocksItem.IsEnabled = true;
            loaded.AfterUpdate += ScheduleRefresh;
            Refresh();
        }
        catch (Exception ex)
        {
            if (!closed)
            {
                Status.Text = ex.Message;
                RetryButton.IsVisible = true;
            }
        }
        finally
        {
            loading = false;
        }
    }

    private async Task<QuoteSource> ChooseTerminalAsync()
    {
        var dialog = new Window
        {
            Title = "Fonte de cotações",
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (caption, source) in new[]
        {
            ("Profit", QuoteSource.Profit),
            ("MetaTrader 5", QuoteSource.MetaTrader),
            ("Cancelar", QuoteSource.None),
        })
        {
            var button = new Button { Content = caption, IsCancel = source == QuoteSource.None };
            button.Click += (_, _) => dialog.Close(source);
            buttons.Children.Add(button);
        }

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children = { new TextBlock { Text = "Qual terminal você quer abrir?" }, buttons },
        };
        return await dialog.ShowDialog<QuoteSource>(this);
    }

    private void ScheduleRefresh(RTDIbovStocks _)
    {
        if (Interlocked.Exchange(ref refreshPending, 1) != 0)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref refreshPending, 0);
            Refresh();
        }, DispatcherPriority.Render);
    }

    private void Refresh()
    {
        if (closed || tracker is not { } model)
            return;

        Status.Text = model.QuoteStatus;
        RTDIBovItemModel[]? auction = null;
        RTDIBovItemModel[]? market = null;
        foreach (var tool in Tools())
        {
            switch (tool)
            {
                case ReferencesTool references:
                    references.Refresh();
                    break;
                case PortfolioTool portfolio:
                    portfolio.Refresh(model);
                    break;
                case AuctionGainersTool or AuctionLosersTool when tool is RankingTool ranking:
                    ranking.Refresh(auction ??= RankingTool.AuctionOrder(model));
                    break;
                case RankingTool ranking:
                    ranking.Refresh(market ??= RankingTool.MarketOrder(model));
                    break;
            }
        }
    }

    private IEnumerable<Control> Tools() =>
        workspaceFactory.Panels.Values.OfType<Dock.Model.Avalonia.Controls.Document>()
            .Select(panel => panel.Content).OfType<Control>();

    private void DisconnectTools()
    {
        foreach (var references in Tools().OfType<ReferencesTool>())
            references.Disconnect();
    }

    private static void LoadTool(Control tool, RTDIbovStocks model)
    {
        if (tool is ReferencesTool references)
            references.Load(model);
        else if (tool is PortfolioTool portfolio)
            portfolio.Load(model);
    }

    private Task ShowMessageAsync(string title, string message, Window owner) =>
        closed ? Task.CompletedTask : MessageDialog.ShowAsync(title, message, owner);

    private async void Retry(object? sender, RoutedEventArgs args) => await LoadAsync();
    private async void ShowAbout(object? sender, RoutedEventArgs args)
    {
        var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3);
        await ShowMessageAsync("Sobre o MarketMonitor",
            $"MarketMonitor {version}\n\nMonitor de cotações da B3, da carteira do Ibovespa e do mini-índice futuro.", this);
    }

    private void ChangeTopmost(object? sender, RoutedEventArgs args) => SetTopmost(TopmostItem.IsChecked);

    private void SetTopmost(bool topmost)
    {
        TopmostItem.IsChecked = Topmost = topmost;
        foreach (var floating in workspaceFactory.HostWindows.OfType<Window>())
            floating.Topmost = Topmost;
    }

    private async void CopyStocks(object? sender, RoutedEventArgs args)
    {
        if (tracker is not { } model || Clipboard is not { } clipboard)
            return;

        await clipboard.SetTextAsync(string.Join(", ", model.Stocks.Select(stock => stock.Code)));
        Status.Text = "Códigos da carteira copiados.";
    }
}
