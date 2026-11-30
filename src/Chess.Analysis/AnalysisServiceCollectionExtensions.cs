using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Chess.Analysis;

public static class AnalysisServiceCollectionExtensions
{
    /// <summary>Stockfish when a binary is configured or on PATH, otherwise the no-op analyzer.</summary>
    public static IHostApplicationBuilder AddMoveQualityAnalysis(this IHostApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection("Analysis");
        var binary = StockfishLocator.Resolve(section["StockfishPath"], Environment.GetEnvironmentVariable("PATH"));
        var depth = section.GetValue("Depth", 12);
        var timeouts = new UciTimeouts(
            TimeSpan.FromSeconds(section.GetValue("HandshakeTimeoutSeconds", UciTimeouts.Default.Handshake.TotalSeconds)),
            TimeSpan.FromSeconds(section.GetValue("SearchTimeoutSeconds", UciTimeouts.Default.Search.TotalSeconds)),
            TimeSpan.FromSeconds(section.GetValue("RetryAfterSeconds", UciTimeouts.Default.RetryAfter.TotalSeconds)));

        builder.Services.AddSingleton<IMoveQualityAnalyzer>(_ => binary is null
            ? new NoOpMoveQualityAnalyzer()
            : new StockfishAnalyzer(binary, depth, timeouts));
        // The same engine answers single-position questions. It is reached through a view that owns nothing: registering the
        // engine itself a second time would have the container dispose it twice, and the second dispose throws.
        builder.Services.AddSingleton<IPositionAnalyzer, SharedEnginePositions>();
        builder.Services.AddHealthChecks().AddCheck<MoveQualityHealthCheck>("stockfish");
        return builder;
    }

    /// <summary>
    /// Single-position analysis through whatever <see cref="IMoveQualityAnalyzer"/> is registered, when it can do it. It is not
    /// disposable, so the container leaves the engine to the registration that created it. An analyzer that cannot look at one
    /// position (a test double, say) gives no analysis.
    /// </summary>
    private sealed class SharedEnginePositions(IMoveQualityAnalyzer engine) : IPositionAnalyzer
    {
        public bool IsAvailable => engine is IPositionAnalyzer positions && positions.IsAvailable;

        public Task<PositionAnalysis?> AnalyzePositionAsync(string fen, int plies, CancellationToken ct) =>
            engine is IPositionAnalyzer positions ? positions.AnalyzePositionAsync(fen, plies, ct) : Task.FromResult<PositionAnalysis?>(null);
    }
}
