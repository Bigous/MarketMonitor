using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using BCJ.B3;
using BCJ.MetaTrader5;
using BCJ.Profit;
using BCJ.Quotes;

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
    private static readonly IValueConverter PriceDisplay = new FuncValueConverter<double, string>(
        value => value > 0 ? value.ToString("N2", CultureInfo.CurrentCulture) : "—");

    private readonly ObservableCollection<RTDIBovItemModel> auctionUp = [];
    private readonly ObservableCollection<RTDIBovItemModel> auctionDown = [];
    private readonly ObservableCollection<RTDIBovItemModel> marketUp = [];
    private readonly ObservableCollection<RTDIBovItemModel> marketDown = [];
    private RTDIbovStocks? tracker;
    private B3GapReference? b3Reference;
    private static readonly string ReferenceFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarketMonitor", "b3-gap-reference.json");
    private bool loading;
    private bool closed;
    private int refreshPending;

    public MainWindow()
    {
        InitializeComponent();
        ConfigureRanking(AuctionUp, auctionUp, nameof(RTDIBovItemModel.VariacaoTeorica));
        ConfigureRanking(AuctionDown, auctionDown, nameof(RTDIBovItemModel.VariacaoTeorica));
        ConfigureRanking(MarketUp, marketUp, nameof(RTDIBovItemModel.Variacao));
        ConfigureRanking(MarketDown, marketDown, nameof(RTDIBovItemModel.Variacao));
        ConfigurePortfolio();
        try
        {
            if (File.Exists(ReferenceFile))
                b3Reference = JsonSerializer.Deserialize<B3GapReference>(File.ReadAllText(ReferenceFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            B3Details.Text = "Não foi possível ler a referência da B3 salva.";
        }
        Opened += async (_, _) => await LoadAsync();
        Closed += (_, _) =>
        {
            closed = true;
            if (tracker != null)
            {
                tracker.AfterUpdate -= ScheduleRefresh;
                tracker.Dispose();
            }
        };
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
            Portfolio.ItemsSource = loaded.Stocks;
            SessionDate.Text = $"Pregão {loaded.FromWhen:dd/MM/yyyy}";
            Divisor.Text = $"Redutor {loaded.Reductor:N8}";
            if (loaded.UsesProfit)
                GapInput.Text = loaded.GapWinIBov.ToString("0.##", CultureInfo.CurrentCulture);
            CopyButton.IsEnabled = true;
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
        bool theoretical = model.QuotesAvailable && model.HasTheoreticalQuotes;
        IndexValue.Text = model.QuotesAvailable && model.HasFullIndex ? Points(model.IBovReal) : "—";
        TheoreticalValue.Text = theoretical ? Points(model.IBovTeorico) : "—";
        FutureValue.Text = model.QuotesAvailable && model.WinFut > 0 ? Points(model.WinFut) : "—";
        AuctionCount.Text = theoretical ? model.IBovEmLeilao.ToString(CultureInfo.CurrentCulture) : "—";
        AuctionWeight.Text = theoretical ? model.IBovReprLeilao.ToString("P2", CultureInfo.CurrentCulture) : "—";
        Contract.Text = model.ContractSummary;
        PortfolioIndexValue.Text = IndexValue.Text;
        PortfolioTheoreticalValue.Text = TheoreticalValue.Text;
        RefreshGap();

        var auction = model.Stocks.Where(stock => model.QuotesAvailable &&
            (model.UsesProfit || stock.PrecoTeorico > 0)).OrderBy(stock => stock.VariacaoTeorica).ToArray();
        var market = model.Stocks.Where(stock => model.QuotesAvailable &&
            (model.UsesProfit || (stock.Cotacao > 0 && stock.Fechamento > 0)))
            .OrderBy(stock => stock.Variacao).ToArray();
        UpdateRanking(auctionUp, auction.Reverse());
        UpdateRanking(auctionDown, auction);
        UpdateRanking(marketUp, market.Reverse());
        UpdateRanking(marketDown, market);
    }

    private static void UpdateRanking(ObservableCollection<RTDIBovItemModel> view, IEnumerable<RTDIBovItemModel> order)
    {
        int target = 0;
        foreach (var stock in order)
        {
            if (target >= view.Count || !ReferenceEquals(view[target], stock))
            {
                int current = view.IndexOf(stock);
                if (current >= 0)
                    view.Move(current, target);
                else
                    view.Insert(target, stock);
            }
            target++;
        }

        while (view.Count > target)
            view.RemoveAt(view.Count - 1);
    }

    private void RefreshGap()
    {
        if (tracker is not { } model)
            return;

        var official = b3Reference is { } saved && saved.Contract == model.QuotedContract &&
            saved.Session == model.ReferenceSession ? saved : null;
        ImportB3Button.IsEnabled = model.QuotedContract is { Length: 6 };
        GapInput.PlaceholderText = official?.Gap.ToString("N2", CultureInfo.CurrentCulture) ?? "Pontos";
        B3Details.Text = official != null
            ? $"B3 · {official.Contract} · {official.Session:dd/MM}\nAjuste {official.Settlement:N2} · IBOV {official.IbovClose:N2}"
            : b3Reference != null ? "Referência salva para outro contrato ou pregão." : "";
        bool hasManual = double.TryParse(GapInput.Text, CultureInfo.CurrentCulture, out double reference)
            && double.IsFinite(reference);
        bool hasReference = hasManual || (string.IsNullOrWhiteSpace(GapInput.Text) && official != null);
        if (!hasManual && official != null)
            reference = (double)official.Gap;
        bool live = model.HasLiveGap;
        bool showTheoretical = model.QuotesAvailable && model.HasTheoreticalQuotes && model.WinFut > 0;
        GapLabel.Text = live ? "Gap atual" : "Gap teórico";
        double? gap = !hasReference ? null
            : live ? model.IBOVUltimo + reference - model.WinFut
            : showTheoretical ? model.IBovTeorico + reference - model.WinFut : null;
        double? weighted = hasReference && showTheoretical
            ? model.IBovTeoricoPonderado + reference - model.WinFut : null;
        GapValue.SignedValue = gap;
        GapValue.Text = gap is { } points ? Points(points) : "—";
        WeightedGapValue.SignedValue = weighted;
        WeightedGapValue.Text = weighted is { } weightedPoints ? Points(weightedPoints) : "—";
    }

    private static string Points(double value) => value.ToString("N0", CultureInfo.CurrentCulture);

    private static void ConfigureRanking(DataGrid grid, ObservableCollection<RTDIBovItemModel> rows, string variation)
    {
        grid.IsReadOnly = true;
        grid.CanUserSortColumns = false;
        grid.Columns.Add(Column("Ativo", nameof(RTDIBovItemModel.Code)));
        grid.Columns.Add(LiveColumn("Variação", variation, "{0:P2}", isVariation: true));
        grid.ItemsSource = rows;
    }

    private void ConfigurePortfolio()
    {
        Portfolio.IsReadOnly = true;
        Portfolio.Columns.Add(Column("Código", nameof(RTDIBovItemModel.Code)));
        Portfolio.Columns.Add(Column("Empresa", nameof(RTDIBovItemModel.Stock)));
        Portfolio.Columns.Add(Column("Tipo", nameof(RTDIBovItemModel.Type)));
        Portfolio.Columns.Add(Column("Qtd. teórica", nameof(RTDIBovItemModel.TheoreticalQuantity), "{0:N0}"));
        Portfolio.Columns.Add(Column("Part. (%)", nameof(RTDIBovItemModel.Part), "{0:N2}"));
        Portfolio.Columns.Add(LiveColumn("Preço teórico", nameof(RTDIBovItemModel.PrecoTeorico), converter: PriceDisplay));
        Portfolio.Columns.Add(LiveColumn("Cotação", nameof(RTDIBovItemModel.Cotacao), converter: PriceDisplay));
        Portfolio.Columns.Add(LiveColumn("Fechamento", nameof(RTDIBovItemModel.Fechamento), converter: PriceDisplay));
        Portfolio.Columns.Add(LiveColumn("Var. teórica", nameof(RTDIBovItemModel.VariacaoTeorica), "{0:P2}", isVariation: true));
        Portfolio.Columns.Add(LiveColumn("Variação", nameof(RTDIBovItemModel.Variacao), "{0:P2}", isVariation: true));
    }

    private static DataGridTextColumn Column(string title, string property, string? format = null) =>
        new()
        {
            Header = title,
            SortMemberPath = property,
            Binding = new ReflectionBinding(property)
            {
                Mode = BindingMode.OneWay,
                StringFormat = format,
            },
        };

    private static DataGridTemplateColumn LiveColumn(string title, string property, string? format = null,
        IValueConverter? converter = null, bool isVariation = false) =>
        new()
        {
            Header = title,
            SortMemberPath = property,
            CellTemplate = new FuncDataTemplate<RTDIBovItemModel>((_, _) =>
            {
                var cell = new QuoteValue
                {
                    Margin = new Thickness(8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsVariation = isVariation,
                };
                if (isVariation)
                    cell.Bind(QuoteValue.SignedValueProperty, new ReflectionBinding(property) { Mode = BindingMode.OneWay });
                cell.Bind(TextBlock.TextProperty, new ReflectionBinding(property)
                {
                    Mode = BindingMode.OneWay,
                    StringFormat = format,
                    Converter = converter,
                });
                return cell;
            }, supportsRecycling: true),
        };

    private void GapChanged(object? sender, TextChangedEventArgs args) => RefreshGap();

    private async void ImportB3(object? sender, RoutedEventArgs args)
    {
        if (tracker?.QuotedContract is not { Length: 6 } contract)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Selecione os boletins da B3 de derivativos e de índices",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Boletins da B3") { Patterns = ["*.zip", "*.xml"] }],
        });
        if (files.Count == 0)
            return;

        var opened = new List<(string Name, Stream Content)>();
        try
        {
            foreach (var file in files)
                opened.Add((file.Name, await file.OpenReadAsync()));
            var reference = await Task.Run(() => B3GapReference.Read(opened, contract));
            if (closed)
                return;
            if (tracker?.QuotedContract != contract)
                throw new InvalidDataException("O contrato cotado mudou durante a importação. Tente novamente.");
            if (tracker.ReferenceSession is not { } session || reference.Session != session)
                throw new InvalidDataException(tracker.ReferenceSession is { } expected
                    ? $"O boletim é de {reference.Session:dd/MM/yyyy}. A cotação usa a sessão de {expected:dd/MM/yyyy}."
                    : "Aguarde o MT5 identificar a data do fechamento de referência.");

            Directory.CreateDirectory(Path.GetDirectoryName(ReferenceFile)!);
            await File.WriteAllTextAsync(ReferenceFile, JsonSerializer.Serialize(reference));
            b3Reference = reference;
            GapInput.Text = "";
            RefreshGap();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException or InvalidDataException)
        {
            await ShowImportErrorAsync(ex.Message);
        }
        finally
        {
            foreach (var (_, stream) in opened)
                stream.Dispose();
        }
    }

    private async Task ShowImportErrorAsync(string message)
    {
        if (closed)
            return;
        var dialog = new Window
        {
            Title = "Importação da B3",
            Width = 440,
            CanResize = false,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var close = new Button { Content = "OK", IsDefault = true, IsCancel = true };
        close.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, close },
        };
        await dialog.ShowDialog(this);
    }

    private async void Retry(object? sender, RoutedEventArgs args) => await LoadAsync();
    private void ChangeTopmost(object? sender, RoutedEventArgs args) =>
        Topmost = sender is CheckBox { IsChecked: true };

    private async void CopyStocks(object? sender, RoutedEventArgs args)
    {
        if (tracker is not { } model || Clipboard is not { } clipboard)
            return;

        await clipboard.SetTextAsync(string.Join(", ", model.Stocks.Select(stock => stock.Code)));
        Status.Text = "Códigos da carteira copiados.";
    }

    private void FloatPanel(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { Tag: string name } button ||
            this.FindControl<ContentControl>(name) is not { Content: DataGrid grid } host)
            return;

        var title = name switch
        {
            "AuctionUpHost" => "Leilão · Valorização",
            "AuctionDownHost" => "Leilão · Desvalorização",
            "MarketUpHost" => "Mercado · Valorização",
            "MarketDownHost" => "Mercado · Desvalorização",
            _ => "Carteira IBOV",
        };
        var note = new TextBlock { Text = "Painel em janela separada.", Margin = new Thickness(8) };
        host.Content = note;
        button.IsEnabled = false;
        var dock = new Button { Content = "Reencaixar", HorizontalAlignment = HorizontalAlignment.Right };
        var layout = new DockPanel { Margin = new Thickness(12), LastChildFill = true };
        DockPanel.SetDock(dock, Dock.Top);
        layout.Children.Add(dock);
        layout.Children.Add(grid);
        var floating = new Window
        {
            Title = title,
            Width = grid == Portfolio ? 920 : 360,
            Height = 450,
            MinWidth = 260,
            MinHeight = 210,
            Content = layout,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dock.Click += (_, _) => floating.Close();
        floating.Closed += (_, _) =>
        {
            layout.Children.Remove(grid);
            if (!closed)
            {
                host.Content = grid;
                button.IsEnabled = true;
            }
        };
        floating.Show(this);
    }
}
