using System.Diagnostics;
using BCJ.Quotes;
using RTDTrading;

namespace BCJ.Profit;

public sealed class ProfitQuotes : IQuoteProvider, IRTDUpdateEvent
{
    public static QuoteProviderRegistration Registration { get; } =
        new(QuoteSource.Profit, "Profit", IsOpen, () => new ProfitQuotes());

    private const string Status = "Fonte: Profit (RTD)";
    private IRtdServer? profit;
    private Task? profitCall;
    private int refreshPending;
    private long nextHeartbeat = Environment.TickCount64 + 10_000;

    public TimeSpan PollInterval => TimeSpan.FromMilliseconds(100);
    public int HeartbeatInterval { get; set; } = 5000;

    private static bool IsOpen() => QuoteSources.IsProcessRunning("profitchart");

    public async Task<QuoteUpdate> StartAsync(IReadOnlyCollection<Topic> topics, bool allowLaunch, CancellationToken cancellation)
    {
        var requested = topics.ToArray();
        var attempt = Task.Run(async () =>
        {
            if (!allowLaunch && !IsOpen())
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
            var result = await attempt.WaitAsync(TimeSpan.FromSeconds(6), cancellation);
            profit = result.Server;
            return new QuoteUpdate(result.Values, Status, true);
        }
        catch (OperationCanceledException)
        {
            _ = CloseLateAttemptAsync(attempt);
            throw;
        }
        catch (TimeoutException ex)
        {
            _ = CloseLateAttemptAsync(attempt);
            throw new InvalidOperationException("O Profit RTD não respondeu a tempo.", ex);
        }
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

    public async Task<QuoteUpdate?> ReadAsync(IReadOnlyCollection<Topic> topics, CancellationToken cancellation)
    {
        var server = profit ?? throw new InvalidOperationException("O servidor RTD está desconectado.");
        if (Volatile.Read(ref refreshPending) < 0)
            throw new InvalidOperationException("A conexão RTD foi encerrada.");
        bool heartbeat = Environment.TickCount64 >= nextHeartbeat;
        if (heartbeat)
            nextHeartbeat = Environment.TickCount64 + 10_000;
        bool refresh = Interlocked.CompareExchange(ref refreshPending, 0, 1) == 1;
        if (!heartbeat && !refresh)
            return null;

        var count = topics.Count;
        var call = Task.Run(() =>
        {
            if (heartbeat && server.Heartbeat() <= 0)
                throw new InvalidOperationException("A conexão RTD foi encerrada.");
            return refresh ? ReadProfit(server, count).ToDictionary() : new Dictionary<int, object?>();
        });
        profitCall = call;
        var values = await call.WaitAsync(TimeSpan.FromSeconds(4), cancellation);
        profitCall = null;
        return new QuoteUpdate(values, Status, true);
    }

    public object? Subscribe(Topic topic) => profit is { } server ? Connect(server, topic) : null;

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

    public void Dispose() => CloseProfit();
}
