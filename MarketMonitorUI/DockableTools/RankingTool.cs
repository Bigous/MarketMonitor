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
        int target = 0;
        foreach (var stock in descending ? order.Reverse() : order)
        {
            if (target >= rows.Count || !ReferenceEquals(rows[target], stock))
            {
                int current = rows.IndexOf(stock);
                if (current >= 0)
                    rows.Move(current, target);
                else
                    rows.Insert(target, stock);
            }
            target++;
        }

        while (rows.Count > target)
            rows.RemoveAt(rows.Count - 1);
    }

    public static RTDIBovItemModel[] AuctionOrder(RTDIbovStocks model) => model.Stocks
        .Where(stock => model.QuotesAvailable && (model.UsesProfit || stock.PrecoTeorico > 0))
        .OrderBy(stock => stock.VariacaoTeorica).ToArray();

    public static RTDIBovItemModel[] MarketOrder(RTDIbovStocks model) => model.Stocks
        .Where(stock => model.QuotesAvailable && (model.UsesProfit || (stock.Cotacao > 0 && stock.Fechamento > 0)))
        .OrderBy(stock => stock.Variacao).ToArray();
}
