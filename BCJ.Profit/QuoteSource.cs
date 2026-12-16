using System.Diagnostics;

namespace BCJ.Profit;

[Flags]
public enum QuoteSource
{
    None = 0,
    Profit = 1,
    MetaTrader = 2,
}

public static class QuoteSources
{
    public static QuoteSource OpenTerminals =>
        (IsRunning("profitchart") ? QuoteSource.Profit : QuoteSource.None)
        | (IsRunning("terminal64") ? QuoteSource.MetaTrader : QuoteSource.None);

    private static bool IsRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var process in processes)
            process.Dispose();
        return processes.Length != 0;
    }
}
