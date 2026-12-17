using System.Diagnostics;

namespace BCJ.Quotes;

internal sealed class QuoteFeed(Dictionary<int, Topic> topics, Action updated) : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private IQuoteProvider? provider;
    private QuoteSource activeSource;
    private bool disposed;

    public string Status { get; private set; } = "";
    public bool IsProfit => activeSource == QuoteSource.Profit;
    public bool IsAvailable { get; private set; }
    public bool HasFullIndex { get; private set; }
    public bool HasTheoretical { get; private set; }
    public bool HasLiveGap { get; private set; }
    public string ContractSummary { get; private set; } = "Vencimento indisponível";
    public string? QuotedContract { get; private set; }
    public DateOnly? ReferenceSession { get; private set; }

    public async Task StartAsync(IEnumerable<QuoteProviderRegistration> registrations, QuoteSource sources, bool allowLaunch)
    {
        var candidates = registrations.Where(item => sources.HasFlag(item.Source)).ToArray();
        var failures = new List<string>();
        for (int i = 0; i < candidates.Length; i++)
        {
            var candidate = candidates[i];
            try
            {
                await ConnectAsync(candidate, allowLaunch && candidates.Length == 1, stop.Token);
                _ = MonitorAsync(candidates[i..]);
                return;
            }
            catch (Exception ex)
            {
                failures.Add($"{candidate.Name}: {ex.Message}");
            }
        }

        Dispose();
        throw new InvalidOperationException($"Nenhuma fonte de cotações disponível. {string.Join(" ", failures)}");
    }

    private async Task ConnectAsync(QuoteProviderRegistration candidate, bool allowLaunch, CancellationToken cancellation)
    {
        if (!allowLaunch && !candidate.IsOpen())
            throw new InvalidOperationException("O terminal está fechado.");
        var connection = candidate.Create();
        try
        {
            var update = await connection.StartAsync(topics.Values.ToArray(), allowLaunch, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Apply(update, candidate.Source);
            provider = connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private async Task MonitorAsync(QuoteProviderRegistration[] candidates)
    {
        var cancellation = stop.Token;
        int current = 0;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                await Task.Delay(provider?.PollInterval ?? TimeSpan.FromSeconds(2), cancellation);
                try
                {
                    if (provider == null)
                    {
                        await ConnectAsync(candidates[current], false, cancellation);
                        Notify();
                    }
                    else if (await provider.ReadAsync(topics.Values.ToArray(), cancellation) is { } update)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (Apply(update, activeSource))
                            Notify();
                    }
                }
                catch (Exception ex) when (!cancellation.IsCancellationRequested)
                {
                    CloseProvider();
                    if (IsAvailable)
                        foreach (var topic in topics.Values)
                            topic.LastReceivedValue = topic.RtdSubject == "DAT" ? "" : 0d;
                    IsAvailable = HasFullIndex = HasTheoretical = HasLiveGap = false;
                    ContractSummary = "Vencimento indisponível";
                    QuotedContract = null;
                    ReferenceSession = null;
                    string status = $"Cotações indisponíveis. {ex.Message}";
                    if (Status != status)
                    {
                        Status = status;
                        Notify();
                    }

                    if (current + 1 < candidates.Length)
                        current++;
                }
            }
        }
        catch (Exception) when (cancellation.IsCancellationRequested) { }
    }

    private bool Apply(QuoteUpdate update, QuoteSource source)
    {
        bool changed = !IsAvailable || Status != update.Status || activeSource != source
            || HasLiveGap != update.HasLiveGap || HasTheoretical != update.HasTheoretical
            || ContractSummary != (update.ContractSummary ?? "Vencimento indisponível")
            || QuotedContract != update.QuotedContract || ReferenceSession != update.ReferenceSession;
        activeSource = source;
        foreach (var (id, value) in update.Values)
        {
            if (topics.TryGetValue(id, out var topic) && !Equals(topic.LastReceivedValue, value))
            {
                topic.LastReceivedValue = value;
                changed = true;
            }
        }

        var stocks = topics.Values.Where(topic => topic.RtdCode.EndsWith("_B_0", StringComparison.Ordinal)
            && topic.RtdCode != "IBOV_B_0" && (topic.RtdSubject is "ULT" or "FEC"))
            .GroupBy(topic => topic.RtdCode).ToArray();
        HasFullIndex = stocks.Length > 0 && stocks.All(stock =>
            stock.Any(topic => topic.LastReceivedValue is double price && price > 0));
        HasTheoretical = update.HasTheoretical;
        HasLiveGap = update.HasLiveGap;
        ContractSummary = update.ContractSummary ?? "Vencimento indisponível";
        QuotedContract = update.QuotedContract;
        ReferenceSession = update.ReferenceSession;
        Status = update.Status;
        IsAvailable = true;
        return changed;
    }

    public void AddTopic(Topic topic)
    {
        if (provider?.Subscribe(topic) is { } value)
            topic.LastReceivedValue = value;
        topics.Add(topic.Id, topic);
    }

    private void Notify()
    {
        try { updated(); }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private void CloseProvider()
    {
        activeSource = QuoteSource.None;
        var connection = provider;
        provider = null;
        connection?.Dispose();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        stop.Cancel();
        CloseProvider();
        stop.Dispose();
    }
}
