using System.Collections.ObjectModel;
using BCJ.Quotes;
using MarketMonitorUI.Components;

namespace MarketMonitorUI.DockableTools;

internal abstract class RankingTool : QuoteGrid
{
    private readonly ObservableCollection<RTDIBovItemModel> rows = [];
    private readonly bool descending;

    protected RankingTool(string variation, bool descending)
    {
        this.descending = descending;
        CanUserSortColumns = false;
        AddTextColumn("Ativo", nameof(RTDIBovItemModel.Code));
        AddQuoteColumn("Variação", variation, "{0:P2}", isVariation: true);
        ItemsSource = rows;
    }

    public void Refresh(RTDIBovItemModel[] order)
    {
        var desired = order.ToHashSet();
        for (int index = rows.Count - 1; index >= 0; index--)
            if (!desired.Contains(rows[index]))
                rows.RemoveAt(index);

        for (int target = 0; target < order.Length; target++)
        {
            var stock = descending ? order[order.Length - 1 - target] : order[target];
            if (target < rows.Count && ReferenceEquals(rows[target], stock))
                continue;

            int current = rows.IndexOf(stock);
            // The DataGrid view handles insert/remove without resetting the whole list.
            if (current >= 0)
                rows.RemoveAt(current);
            rows.Insert(target, stock);
        }
    }

    public static RTDIBovItemModel[] AuctionOrder(RTDIbovStocks model) => model.Stocks
        .Where(stock => model.QuotesAvailable && (model.UsesProfit || stock.PrecoTeorico > 0))
        .OrderBy(stock => stock.VariacaoTeorica).ToArray();

    public static RTDIBovItemModel[] MarketOrder(RTDIbovStocks model) => model.Stocks
        .Where(stock => model.QuotesAvailable && (model.UsesProfit || (stock.Cotacao > 0 && stock.Fechamento > 0)))
        .OrderBy(stock => stock.Variacao).ToArray();
}
