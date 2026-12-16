using System.Diagnostics;
using RTDTrading;

namespace BCJ.Profit;

internal sealed class QuoteFeed(Dictionary<int, Topic> topics, Action updated) : IDisposable, IRTDUpdateEvent
{
    private readonly CancellationTokenSource stop = new();
    private IRtdServer? profit;
    private Task? profitCall;
    private MetaTraderQuotes? metaTrader;
    private int refreshPending;
    private bool disposed;
    private QuoteSource sources;
    private bool allowMetaTraderLaunch;

    public string Status { get; private set; } = "";
    public bool IsProfit => profit != null;
    public bool IsAvailable { get; private set; }
    public bool HasFullIndex { get; private set; }
    public bool HasTheoretical { get; private set; }
    public bool HasLiveGap { get; private set; }
    public string ContractSummary { get; private set; } = "Vencimento indisponível";
    public int HeartbeatInterval { get; set; } = 5000;

    public async Task StartAsync(QuoteSource sources, bool allowLaunch)
    {
        this.sources = sources;
        allowMetaTraderLaunch = allowLaunch && sources == QuoteSource.MetaTrader;
        var failures = new List<string>();
        if (sources.HasFlag(QuoteSource.Profit))
        {
            try
            {
                await StartProfitAsync(allowLaunch);
                _ = MonitorAsync();
                return;
            }
            catch (Exception ex)
            {
                CloseProfit();
                failures.Add($"Profit: {ex.Message}");
            }
        }

        if (sources.HasFlag(QuoteSource.MetaTrader))
        {
            try
            {
                await ReadMetaTraderAsync(stop.Token);
                _ = MonitorAsync();
                return;
            }
            catch (Exception ex)
            {
                failures.Add($"MetaTrader 5: {ex.Message}");
            }
        }

        Dispose();
        throw new InvalidOperationException($"Nenhuma fonte de cotações disponível. {string.Join(" ", failures)}");
    }

    private async Task StartProfitAsync(bool allowLaunch)
    {
        var requested = topics.Values.ToArray();
        var attempt = Task.Run(async () =>
        {
            if (!allowLaunch && !QuoteSources.OpenTerminals.HasFlag(QuoteSource.Profit))
                throw new InvalidOperationException("O terminal foi fechado.");
            var type = Type.GetTypeFromProgID("RTDTrading.RTDServer");
            if (type == null || Activator.CreateInstance(type) is not IRtdServer server)
                throw new InvalidOperationException("Servidor RTD indisponível.");
            try
            {
                if (server.ServerStart(this) <= 0)
                    throw new InvalidOperationException("O servidor RTD recusou a conexão.");
                var values = requested.ToDictionary(topic => topic.Id, topic => Connect(server, topic));
                if (!HasStockPrices(requested, values))
                {
                    await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                    foreach (var (id, value) in ReadProfit(server, requested.Length))
                        values[id] = value;
                }
                if (!HasStockPrices(requested, values))
                    throw new InvalidOperationException("O Profit não forneceu cotações da carteira.");
                return (Server: server, Values: values);
            }
            catch
            {
                _ = Task.Run(() => Terminate(server));
                throw;
            }
        });

        try
        {
            var result = await attempt.WaitAsync(TimeSpan.FromSeconds(6), stop.Token);
            profit = result.Server;
            foreach (var (id, value) in result.Values)
                if (topics.TryGetValue(id, out var topic))
                    topic.LastReceivedValue = value;
        }
        catch (TimeoutException ex)
        {
            _ = CloseLateAttemptAsync(attempt);
            throw new InvalidOperationException("O Profit RTD não respondeu a tempo.", ex);
        }
        IsAvailable = true;
        UpdateProfitCoverage();
        HasTheoretical = true;
        Status = "Fonte: Profit (RTD)";
    }

    private static async Task CloseLateAttemptAsync(Task<(IRtdServer Server, Dictionary<int, object?> Values)> attempt)
    {
        try { Terminate((await attempt.ConfigureAwait(false)).Server); }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private static bool IsStockPrice(Topic topic) =>
        topic.RtdCode.EndsWith("_B_0", StringComparison.Ordinal) && topic.RtdCode != "IBOV_B_0"
        && (topic.RtdSubject is "ULT" or "FEC");

    private static bool HasStockPrices(IEnumerable<Topic> requested, Dictionary<int, object?> values) =>
        requested.Any(topic => IsStockPrice(topic) && values.TryGetValue(topic.Id, out var value)
            && value is double price && price > 0);

    private void UpdateProfitCoverage() =>
        HasFullIndex = topics.Values.Where(IsStockPrice).GroupBy(topic => topic.RtdCode)
            .All(stock => stock.Any(topic => topic.LastReceivedValue is double price && price > 0));

    private async Task MonitorAsync()
    {
        var cancellation = stop.Token;
        var nextHeartbeat = Environment.TickCount64 + 10_000;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                await Task.Delay(profit != null ? 100 : 2000, cancellation);
                try
                {
                    if (profit is { } server)
                    {
                        if (Volatile.Read(ref refreshPending) < 0)
                            throw new InvalidOperationException("A conexão RTD foi encerrada.");
                        bool heartbeat = Environment.TickCount64 >= nextHeartbeat;
                        if (heartbeat)
                            nextHeartbeat = Environment.TickCount64 + 10_000;
                        bool refresh = Interlocked.CompareExchange(ref refreshPending, 0, 1) == 1;
                        if (heartbeat || refresh)
                        {
                            int count = topics.Count;
                            var call = Task.Run(() =>
                            {
                                if (heartbeat && server.Heartbeat() <= 0)
                                    throw new InvalidOperationException("A conexão RTD foi encerrada.");
                                return refresh ? ReadProfit(server, count).ToArray() : [];
                            });
                            profitCall = call;
                            var values = await call.WaitAsync(TimeSpan.FromSeconds(4), cancellation);
                            profitCall = null;
                            foreach (var (id, value) in values)
                                if (topics.TryGetValue(id, out var topic))
                                    topic.LastReceivedValue = value;
                            UpdateProfitCoverage();
                            Notify();
                        }
                    }
                    else
                    {
                        if (await ReadMetaTraderAsync(cancellation))
                            Notify();
                    }
                }
                catch (Exception ex) when (!cancellation.IsCancellationRequested)
                {
                    CloseProfit();
                    metaTrader?.Dispose();
                    metaTrader = null;
                    if (IsAvailable)
                        foreach (var topic in topics.Values)
                            topic.LastReceivedValue = topic.RtdSubject == "DAT" ? "" : 0d;
                    IsAvailable = false;
                    HasFullIndex = false;
                    HasTheoretical = false;
                    HasLiveGap = false;
                    Status = $"Cotações indisponíveis. {ex.Message}";
                    Notify();
                    if (!sources.HasFlag(QuoteSource.MetaTrader))
                        return;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }

    private async Task<bool> ReadMetaTraderAsync(CancellationToken cancellation)
    {
        var requested = topics.Values.ToArray();
        var codes = requested.Select(topic => Code(topic.RtdCode)).Distinct().ToArray();
        metaTrader ??= new MetaTraderQuotes(allowMetaTraderLaunch);
        allowMetaTraderLaunch = false;
        var quotes = await metaTrader.ReadAsync(codes, cancellation);
        cancellation.ThrowIfCancellationRequested();

        var stocks = codes.Where(code => code is not ("IBOV" or "WINFUT")).ToArray();
        var coverage = stocks.Count(code => quotes.TryGetValue(code, out var quote)
            && (quote.Last is > 0 || quote.Close is > 0));
        if (coverage == 0 && (!quotes.TryGetValue("WINFUT", out var future) || future.Last is not > 0))
            throw new InvalidOperationException("O MetaTrader 5 não retornou cotações para os símbolos solicitados.");

        int estimates = stocks.Count(code => quotes.TryGetValue(code, out var quote) && quote.Theoretical is > 0);
        int rejected = stocks.Count(code => quotes.TryGetValue(code, out var quote) && quote.BookRejected);
        quotes.TryGetValue("WINFUT", out var mini);
        var contractSummary = mini is { Contract: { } contract, Expiry: { } expiry }
            ? $"{contract} · vence em {expiry:dd/MM/yyyy}" : "Vencimento indisponível";
        if (mini?.QuoteContract is { } quoteContract && quoteContract != mini.Contract)
            contractSummary += $"\nCotação: {quoteContract}";
        bool liveGap = metaTrader.IsRegularSession
            && quotes.TryGetValue("IBOV", out var index) && index.IsFromSession(metaTrader.SessionTime)
            && mini?.IsFromSession(metaTrader.SessionTime) == true;
        var phase = metaTrader.IsRegularSession ? "pregão regular" : $"leilão estimado {estimates}";
        var status = $"MetaTrader 5 · carteira {coverage}/{stocks.Length} · {phase}";
        if (rejected > 0)
            status += $" · {rejected} fora do spread";
        bool changed = Status != status || HasLiveGap != liveGap || ContractSummary != contractSummary;
        ContractSummary = contractSummary;
        foreach (var topic in requested)
        {
            quotes.TryGetValue(Code(topic.RtdCode), out var quote);
            object value = topic.RtdSubject switch
            {
                "ULT" => quote?.Last ?? 0d,
                "FEC" => quote?.Close ?? 0d,
                "PRT" => quote?.Theoretical ?? 0d,
                "DAT" => "",
                _ => 0d,
            };
            if (!Equals(topic.LastReceivedValue, value))
            {
                topic.LastReceivedValue = value;
                changed = true;
            }
        }
        IsAvailable = true;
        HasFullIndex = stocks.Length > 0 && coverage == stocks.Length;
        HasTheoretical = HasFullIndex && estimates > 0;
        HasLiveGap = liveGap;
        Status = status;
        return changed;
    }

    public void AddTopic(Topic topic)
    {
        if (profit != null)
            topic.LastReceivedValue = Connect(profit, topic);
        topics.Add(topic.Id, topic);
    }

    private static string Code(string rtdCode) =>
        rtdCode.EndsWith("_B_0", StringComparison.Ordinal) || rtdCode.EndsWith("_F_0", StringComparison.Ordinal)
            ? rtdCode[..^4] : rtdCode;

    private static object? Connect(IRtdServer server, Topic topic)
    {
        Array fields = topic.RtdTopic();
        bool newValues = true;
        return server.ConnectData(topic.Id, ref fields, ref newValues);
    }

    private static IEnumerable<(int Id, object? Value)> ReadProfit(IRtdServer server, int count)
    {
        var values = server.RefreshData(ref count);
        if (values == null)
            yield break;
        for (var i = 0; i < values.GetLength(1); i++)
        {
            if (values.GetValue(0, i) is int id)
                yield return (id, values.GetValue(1, i));
        }
    }

    public void UpdateNotify() => Interlocked.CompareExchange(ref refreshPending, 1, 0);
    public void Disconnect() => Interlocked.Exchange(ref refreshPending, -1);

    private void Notify()
    {
        try { updated(); }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private void CloseProfit()
    {
        var server = profit;
        profit = null;
        var pending = profitCall;
        profitCall = null;
        if (server != null)
            _ = Task.Run(async () =>
            {
                if (pending != null)
                {
                    try { await pending.ConfigureAwait(false); }
                    catch (Exception ex) { Debug.WriteLine(ex); }
                }
                Terminate(server);
            });
    }

    private static void Terminate(IRtdServer server)
    {
        try { server.ServerTerminate(); }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        stop.Cancel();
        CloseProfit();
        metaTrader?.Dispose();
        stop.Dispose();
    }
}
