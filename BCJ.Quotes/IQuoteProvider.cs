namespace BCJ.Quotes;

public interface IQuoteProvider : IDisposable
{
    TimeSpan PollInterval { get; }
    Task<QuoteUpdate> StartAsync(IReadOnlyCollection<Topic> topics, bool allowLaunch, CancellationToken cancellation);
    Task<QuoteUpdate?> ReadAsync(IReadOnlyCollection<Topic> topics, CancellationToken cancellation);
    object? Subscribe(Topic topic) => null;
}

public sealed record QuoteUpdate(
    IReadOnlyDictionary<int, object?> Values,
    string Status,
    bool HasTheoretical,
    bool HasLiveGap = false,
    string? ContractSummary = null,
    string? QuotedContract = null,
    DateOnly? ReferenceSession = null);

public sealed record QuoteProviderRegistration(
    QuoteSource Source,
    string Name,
    Func<bool> IsOpen,
    Func<IQuoteProvider> Create);
