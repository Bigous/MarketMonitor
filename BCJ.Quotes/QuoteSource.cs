using System.Diagnostics;

namespace BCJ.Quotes;

[Flags]
public enum QuoteSource
{
    None = 0,
    Profit = 1,
    MetaTrader = 2,
}

public static class QuoteSources
{
    public static QuoteSource OpenTerminals(IEnumerable<QuoteProviderRegistration> providers) =>
        providers.Where(provider => provider.IsOpen()).Aggregate(QuoteSource.None, (open, provider) => open | provider.Source);

    public static bool IsProcessRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var process in processes)
            process.Dispose();
        return processes.Length != 0;
    }
}
