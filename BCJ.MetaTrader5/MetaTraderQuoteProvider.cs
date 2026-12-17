using BCJ.Quotes;

namespace BCJ.MetaTrader5;

public sealed class MetaTraderQuoteProvider : IQuoteProvider
{
    public static QuoteProviderRegistration Registration { get; } =
        new(QuoteSource.MetaTrader, "MetaTrader 5", () => QuoteSources.IsProcessRunning("terminal64"),
            () => new MetaTraderQuoteProvider());

    private MetaTraderQuotes? client;
    public MetaTraderQuoteProvider(TimeSpan? pollInterval = null) =>
        PollInterval = pollInterval ?? TimeSpan.FromSeconds(2);

    public TimeSpan PollInterval { get; }

    public Task<QuoteUpdate> StartAsync(IReadOnlyCollection<Topic> topics, bool allowLaunch, CancellationToken cancellation)
    {
        client = new MetaTraderQuotes(allowLaunch);
        return ReadUpdateAsync(topics, cancellation);
    }

    public async Task<QuoteUpdate?> ReadAsync(IReadOnlyCollection<Topic> topics, CancellationToken cancellation) =>
        await ReadUpdateAsync(topics, cancellation).ConfigureAwait(false);

    private async Task<QuoteUpdate> ReadUpdateAsync(IReadOnlyCollection<Topic> requested, CancellationToken cancellation)
    {
        var client = this.client ?? throw new InvalidOperationException("MetaTrader 5 desconectado.");
        var codes = requested.Select(topic => Code(topic.RtdCode)).Distinct().ToArray();
        var quotes = await client.ReadAsync(codes, cancellation).ConfigureAwait(false);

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
        bool liveGap = client.IsRegularSession
            && quotes.TryGetValue("IBOV", out var index) && index.IsFromSession(client.SessionTime)
            && mini?.IsFromSession(client.SessionTime) == true;
        var phase = client.IsRegularSession ? "pregão regular" : $"leilão estimado {estimates}";
        var status = $"MetaTrader 5 · carteira {coverage}/{stocks.Length} · {phase}";
        if (rejected > 0)
            status += $" · {rejected} fora do spread";
        var values = new Dictionary<int, object?>();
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
            values.Add(topic.Id, value);
        }
        return new QuoteUpdate(values, status, estimates > 0 && coverage == stocks.Length, liveGap, contractSummary,
            mini?.QuoteContract, quotes.GetValueOrDefault("IBOV")?.ReferenceSession);
    }

    private static string Code(string rtdCode) =>
        rtdCode.EndsWith("_B_0", StringComparison.Ordinal) || rtdCode.EndsWith("_F_0", StringComparison.Ordinal)
            ? rtdCode[..^4] : rtdCode;

    public void Dispose() => client?.Dispose();
}
