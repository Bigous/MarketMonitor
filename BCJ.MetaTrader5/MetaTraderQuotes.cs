using System.Diagnostics;
using System.Text.Json;

namespace BCJ.MetaTrader5;

internal sealed class MetaTraderQuotes : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
    private readonly Process process;
    private readonly Task<string> errors;
    public DateTimeOffset SessionTime { get; private set; }
    public bool IsRegularSession { get; private set; }

    public MetaTraderQuotes(bool allowLaunch)
    {
        string? configuredPath = Environment.GetEnvironmentVariable("MARKETMONITOR_MT5_TERMINAL");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var terminal in Process.GetProcessesByName("terminal64"))
        {
            using (terminal)
            {
                try
                {
                    if (terminal.MainModule?.FileName is string path)
                        paths.Add(path);
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
        }

        if (paths.Count == 0 && allowLaunch)
        {
            if (File.Exists(configuredPath))
                paths.Add(configuredPath);
            else
                foreach (var directory in Directory.EnumerateDirectories(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)))
                {
                    var executable = Path.Combine(directory, "terminal64.exe");
                    if (File.Exists(executable))
                        paths.Add(executable);
                }
        }

        string terminalPath = configuredPath != null && paths.Contains(configuredPath) ? configuredPath : paths.Count switch
        {
            0 => throw new InvalidOperationException(allowLaunch ? "Instalação do MetaTrader 5 não localizada." : "Abra o terminal MetaTrader 5."),
            1 => paths.Single(),
            _ => throw new InvalidOperationException("Defina MARKETMONITOR_MT5_TERMINAL para escolher o terminal."),
        };

        string? python = Environment.GetEnvironmentVariable("MARKETMONITOR_MT5_PYTHON");
        if (string.IsNullOrWhiteSpace(python))
        {
            var portable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MarketMonitor", "MetaTrader5", "python.exe");
            python = File.Exists(portable) ? portable : "python.exe";
        }

        using var script = new StreamReader(typeof(MetaTraderQuotes).Assembly
            .GetManifestResourceStream("BCJ.MetaTrader5.MetaTraderQuotes.py")!);
        var start = new ProcessStartInfo(python)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add("-X");
        start.ArgumentList.Add("utf8");
        start.ArgumentList.Add("-u");
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(script.ReadToEnd());
        start.ArgumentList.Add(terminalPath);
        start.ArgumentList.Add(Environment.GetEnvironmentVariable("MARKETMONITOR_MT5_WIN") ?? "WIN$N");

        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("Falha ao iniciar o Python do MetaTrader 5.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException("Instale o Python com o pacote MetaTrader5 ou defina MARKETMONITOR_MT5_PYTHON.", ex);
        }
        errors = process.StandardError.ReadToEndAsync();
    }

    public async Task<IReadOnlyDictionary<string, Quote>> ReadAsync(IEnumerable<string> codes, CancellationToken cancellation)
    {
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SaoPaulo);
        SessionTime = local;
        bool tradingDay = local.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        IsRegularSession = tradingDay && local.TimeOfDay >= TimeSpan.FromHours(10)
            && local.TimeOfDay < new TimeSpan(17, 55, 0);
        bool opening = tradingDay
            && local.TimeOfDay >= new TimeSpan(9, 45, 0) && local.TimeOfDay < new TimeSpan(10, 0, 0);
        var reply = await ExchangeAsync(new { codes, opening }, TimeSpan.FromSeconds(12), cancellation).ConfigureAwait(false);
        return reply.Quotes ?? throw new InvalidOperationException("Resposta inválida do MetaTrader 5.");
    }

    public async Task<MetaTraderGapEstimate> EstimateGapAsync(string symbol, CancellationToken cancellation)
    {
        var reply = await ExchangeAsync(new { estimateGap = true, symbol }, TimeSpan.FromSeconds(30), cancellation).ConfigureAwait(false);
        return reply.Gap ?? throw new InvalidOperationException("O MetaTrader 5 não retornou a estimativa do gap.");
    }

    private async Task<Reply> ExchangeAsync(object payload, TimeSpan limit, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(limit);
        try
        {
            var request = JsonSerializer.Serialize(payload);
            await process.StandardInput.WriteLineAsync(request.AsMemory(), timeout.Token).ConfigureAwait(false);
            var line = await process.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (line == null)
            {
                var reason = await errors.WaitAsync(timeout.Token).ConfigureAwait(false);
                Debug.WriteLine(reason);
                throw new InvalidOperationException(reason.Contains("No module named", StringComparison.Ordinal)
                    ? "Instale o pacote Python MetaTrader5."
                    : "O processo de cotações do MetaTrader 5 encerrou.");
            }

            var reply = JsonSerializer.Deserialize<Reply>(line, JsonOptions);
            if (reply is null || reply.Error is not null)
                throw new InvalidOperationException(reply?.Error ?? "Resposta inválida do MetaTrader 5.");
            return reply;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new TimeoutException("O MetaTrader 5 não respondeu a tempo.");
        }
    }

    public void Dispose()
    {
        try
        {
            if (!process.HasExited)
            {
                process.StandardInput.Close();
                if (!process.WaitForExit(250))
                    process.Kill();
            }
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        finally
        {
            process.Dispose();
        }
    }

    internal sealed record Quote(double? Last, double? Close, double? Theoretical, bool BookRejected, long? TickTime,
        string? Contract, DateOnly? Expiry, string? QuoteContract, DateOnly? ReferenceSession)
    {
        public bool IsFromSession(DateTimeOffset session) => Last is > 0 && TickTime is > 0
            && DateTimeOffset.FromUnixTimeSeconds(TickTime.Value).ToOffset(session.Offset).Date == session.Date;
    }
    private sealed record Reply(Dictionary<string, Quote>? Quotes, string? Error, MetaTraderGapEstimate? Gap);
}
