namespace BCJ.MetaTrader5;

public sealed record MetaTraderGapEstimate(
    DateOnly Session, string Symbol, DateTimeOffset WindowEnd, double Vwap, double IbovClose, int Trades)
{
    public double Gap => Vwap - IbovClose;

    public static async Task<MetaTraderGapEstimate> CalculateAsync(string contract, CancellationToken cancellation = default)
    {
        using var client = new MetaTraderQuotes(allowLaunch: false);
        return await client.EstimateGapAsync(contract, cancellation).ConfigureAwait(false);
    }
}
