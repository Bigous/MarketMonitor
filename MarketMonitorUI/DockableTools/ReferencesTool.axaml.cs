using BCJ.MetaTrader5;
using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BCJ.B3;
using BCJ.Quotes;
using MarketMonitorUI.Components;

namespace MarketMonitorUI.DockableTools;

public partial class ReferencesTool : UserControl
{
    private static readonly string ReferenceFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarketMonitor", "b3-gap-reference.json");
    private RTDIbovStocks? tracker;
    private B3GapReference? b3Reference;
    private bool closed;
    private CancellationTokenSource? gapCalculation;
    private MetaTraderGapEstimate? estimate;
    private string? estimatedInput;

    public ReferencesTool()
    {
        InitializeComponent();
        if (Design.IsDesignMode)
            return;

        try
        {
            if (File.Exists(ReferenceFile))
                b3Reference = JsonSerializer.Deserialize<B3GapReference>(File.ReadAllText(ReferenceFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            B3Details.Text = "Não foi possível ler a referência da B3 salva.";
        }
    }

    public void Load(RTDIbovStocks model)
    {
        tracker = model;
        if (model.UsesProfit)
            GapInput.Text = model.GapWinIBov.ToString("0.##", CultureInfo.CurrentCulture);
    }

    public void Disconnect()
    {
        closed = true;
        tracker = null;
        gapCalculation?.Cancel();
    }

    public void Refresh()
    {
        if (tracker is not { } model)
            return;

        bool theoretical = model.QuotesAvailable && model.HasTheoreticalQuotes;
        IndexValue.Text = model.QuotesAvailable && model.HasFullIndex ? Points(model.IBovReal) : "—";
        TheoreticalValue.Text = theoretical ? Points(model.IBovTeorico) : "—";
        FutureValue.Text = model.QuotesAvailable && model.WinFut > 0 ? Points(model.WinFut) : "—";
        AuctionCount.Text = theoretical ? model.IBovEmLeilao.ToString(CultureInfo.CurrentCulture) : "—";
        AuctionWeight.Text = theoretical ? model.IBovReprLeilao.ToString("P2", CultureInfo.CurrentCulture) : "—";
        Contract.Text = model.ContractSummary;
        RefreshGap();
    }

    private void RefreshGap()
    {
        if (tracker is not { } model)
            return;

        var official = b3Reference is { } saved && saved.Contract == model.QuotedContract &&
            saved.Session == model.ReferenceSession ? saved : null;
        ImportB3Button.IsEnabled = model.QuotedContract is { Length: 6 } && gapCalculation == null;
        CalculateGapButton.IsEnabled = ImportB3Button.IsEnabled;
        if (estimate is { } calculated && (calculated.Symbol != model.QuotedContract ||
            (model.ReferenceSession is { } session && calculated.Session != session)))
        {
            estimate = null;
            if (GapInput.Text == estimatedInput)
                GapInput.Text = "";
            estimatedInput = null;
        }
        EstimateDetails.Text = gapCalculation != null ? "Calculando no MetaTrader 5…"
            : estimate is { } result ? $"Estimativa MT5 · {result.Symbol} · {result.Session:dd/MM}\nÚltimos 15 min até {result.WindowEnd:HH:mm:ss} · VWAP {result.Vwap:N2} · IBOV {result.IbovClose:N2}"
            : "";
        EstimateDetails.IsVisible = !string.IsNullOrEmpty(EstimateDetails.Text);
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

    private void GapChanged(object? sender, TextChangedEventArgs args)
    {
        if (GapInput.Text != estimatedInput)
        {
            estimate = null;
            estimatedInput = null;
        }
        RefreshGap();
    }

    private async void CalculateGap(object? sender, RoutedEventArgs args)
    {
        if (tracker?.QuotedContract is not { Length: 6 } contract || gapCalculation != null)
            return;

        using var cancellation = new CancellationTokenSource();
        gapCalculation = cancellation;
        var originalInput = GapInput.Text;
        RefreshGap();
        try
        {
            var result = await MetaTraderGapEstimate.CalculateAsync(contract, cancellation.Token);
            if (closed)
                return;
            if (tracker?.QuotedContract != contract || (tracker.ReferenceSession is { } session && result.Session != session))
                throw new InvalidOperationException("O contrato ou pregão do cálculo não corresponde à cotação atual. Tente novamente.");

            if (GapInput.Text == originalInput)
            {
                estimate = result;
                estimatedInput = result.Gap.ToString("0.##", CultureInfo.CurrentCulture);
                GapInput.Text = estimatedInput;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or JsonException)
        {
            if (!closed && TopLevel.GetTopLevel(this) is Window owner)
                await MessageDialog.ShowAsync("Calcular gap", ex.Message, owner);
        }
        finally
        {
            gapCalculation = null;
            if (!closed)
                RefreshGap();
        }
    }

    private async void ImportB3(object? sender, RoutedEventArgs args)
    {
        if (tracker?.QuotedContract is not { Length: 6 } contract)
            return;

        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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
            if (!closed && TopLevel.GetTopLevel(this) is Window currentOwner)
                await MessageDialog.ShowAsync("Importação da B3", ex.Message, currentOwner);
        }
        finally
        {
            foreach (var (_, stream) in opened)
                stream.Dispose();
        }
    }
}
