using Chess.Analysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Chess.Api.Tests.Analysis;

public class AnalysisRegistrationTests
{
    [Fact]
    public async Task OneEngineAnswersBothQuestionsAndStoppingTheHostDisposesItOnce()
    {
        // Any existing file is a "binary" here: the analyzer starts no process until it is asked for a search.
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["Analysis:StockfishPath"] = Environment.ProcessPath;
        builder.AddMoveQualityAnalysis();
        var services = builder.Services.BuildServiceProvider();

        var quality = services.GetRequiredService<IMoveQualityAnalyzer>();
        var positions = services.GetRequiredService<IPositionAnalyzer>();

        Assert.IsType<StockfishAnalyzer>(quality);
        Assert.Equal(quality.IsAvailable, positions.IsAvailable);

        // The container disposes what it created. Two registrations of one engine must not dispose it twice (the second
        // dispose of the process wrapper throws), or stopping the host fails.
        await services.DisposeAsync();
    }

    [Fact]
    public async Task WithoutABinaryBothQuestionsAreAnsweredByNothing()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["Analysis:StockfishPath"] = Path.Combine(Path.GetTempPath(), "no-such-stockfish-" + Guid.NewGuid());
        builder.AddMoveQualityAnalysis();
        await using var services = builder.Services.BuildServiceProvider();

        // An explicit path is never second-guessed by the PATH (StockfishLocator), so this is the no-op analyzer on any machine.
        var quality = services.GetRequiredService<IMoveQualityAnalyzer>();
        var positions = services.GetRequiredService<IPositionAnalyzer>();

        Assert.IsType<NoOpMoveQualityAnalyzer>(quality);
        Assert.False(quality.IsAvailable);
        Assert.False(positions.IsAvailable);
        Assert.Null(await positions.AnalyzePositionAsync("8/8/8/8/8/8/8/8 w - - 0 1", 6, CancellationToken.None));
    }

    [Fact]
    public async Task AnAnalyzerThatCannotLookAtOnePositionGivesNoAnalysis()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.AddMoveQualityAnalysis();
        builder.Services.AddSingleton<IMoveQualityAnalyzer>(new OnlyMoveQuality()); // a later registration wins, as a test double does
        await using var services = builder.Services.BuildServiceProvider();

        var positions = services.GetRequiredService<IPositionAnalyzer>();

        Assert.False(positions.IsAvailable);
        Assert.Null(await positions.AnalyzePositionAsync("8/8/8/8/8/8/8/8 w - - 0 1", 6, CancellationToken.None));
    }

    private sealed class OnlyMoveQuality : IMoveQualityAnalyzer
    {
        public bool IsAvailable => true;

        public Task<IReadOnlyList<MoveQuality>> AnalyzeAsync(string startFen, IReadOnlyList<string> sanMoves, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MoveQuality>>([]);

        public Task<int?> EvaluateAsync(string fen, CancellationToken ct) => Task.FromResult<int?>(null);
    }
}
