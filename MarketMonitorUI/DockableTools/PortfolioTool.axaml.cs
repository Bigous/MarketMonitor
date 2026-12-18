using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using BCJ.Quotes;
using MarketMonitorUI.Components;

namespace MarketMonitorUI.DockableTools;

public partial class PortfolioTool : UserControl
{
    internal QuoteGrid Quotes => Portfolio;

    private static readonly IValueConverter PriceDisplay = new FuncValueConverter<double, string>(
        value => value > 0 ? value.ToString("N2", CultureInfo.CurrentCulture) : "—");

    public PortfolioTool()
    {
        InitializeComponent();
        Portfolio.AddTextColumn("Código", nameof(RTDIBovItemModel.Code));
        Portfolio.AddTextColumn("Empresa", nameof(RTDIBovItemModel.Stock));
        Portfolio.AddTextColumn("Tipo", nameof(RTDIBovItemModel.Type));
        Portfolio.AddTextColumn("Qtd. teórica", nameof(RTDIBovItemModel.TheoreticalQuantity), "{0:N0}");
        Portfolio.AddTextColumn("Part. (%)", nameof(RTDIBovItemModel.Part), "{0:N2}");
        Portfolio.AddQuoteColumn("Preço teórico", nameof(RTDIBovItemModel.PrecoTeorico), converter: PriceDisplay);
        Portfolio.AddQuoteColumn("Cotação", nameof(RTDIBovItemModel.Cotacao), converter: PriceDisplay);
        Portfolio.AddQuoteColumn("Fechamento", nameof(RTDIBovItemModel.Fechamento), converter: PriceDisplay);
        Portfolio.AddQuoteColumn("Var. teórica", nameof(RTDIBovItemModel.VariacaoTeorica), "{0:P2}", isVariation: true);
        Portfolio.AddQuoteColumn("Variação", nameof(RTDIBovItemModel.Variacao), "{0:P2}", isVariation: true);
    }

    public void Load(RTDIbovStocks tracker)
    {
        Portfolio.ItemsSource = tracker.Stocks;
        SessionDate.Text = $"Pregão {tracker.FromWhen:dd/MM/yyyy}";
        Divisor.Text = $"Redutor {tracker.Reductor:N8}";
    }

    public void Refresh(RTDIbovStocks model)
    {
        PortfolioIndexValue.Text = model.QuotesAvailable && model.HasFullIndex
            ? model.IBovReal.ToString("N0", CultureInfo.CurrentCulture) : "—";
        PortfolioTheoreticalValue.Text = model.QuotesAvailable && model.HasTheoreticalQuotes
            ? model.IBovTeorico.ToString("N0", CultureInfo.CurrentCulture) : "—";
    }
}
