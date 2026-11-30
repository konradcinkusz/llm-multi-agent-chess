using Chess.Analysis;
using Xunit;

namespace Chess.Api.Tests.Analysis;

public class PositionAnalysisTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";
    private const string BlackIsMated = "rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3";

    [Fact]
    public void TheLineIsTheMovesAfterPvOfTheLastScoredInfoLineAndDoesNotChangeWhenSearchesAreEqual()
    {
        var search = UciTranscript.Parse([
            "info depth 1 score cp 10 pv e2e4",
            "info depth 2 score cp 20 pv e2e4 e7e5 g1f3",
            "bestmove e2e4 ponder e7e5",
        ]);

        Assert.Equal(["e2e4", "e7e5", "g1f3"], search.Line);
        Assert.Equal(new UciSearch(20, "e2e4"), search); // the line is extra: two searches are equal by score and best move
    }

    [Fact]
    public void AnInfoLineWithoutPvGivesAnEmptyLine()
    {
        var search = UciTranscript.Parse(["info depth 1 score cp 10", "bestmove e2e4"]);

        Assert.Empty(search.Line);
    }

    [Fact]
    public async Task TheLineIsNamedInSanAndCutToTheAskedPlies()
    {
        var engine = new ScriptedUciEngine().Answer(StartFen, "", new UciSearch(30, "e2e4") { Line = ["e2e4", "e7e5", "g1f3", "b8c6"] });
        await using var analyzer = new StockfishAnalyzer(engine, depth: 12);

        var analysis = await analyzer.AnalyzePositionAsync(StartFen, plies: 3, CancellationToken.None);

        Assert.Equal(new PositionAnalysis(30, ["e4", "e5", "Nf3"]), analysis, PositionComparer.Instance);
    }

    [Fact]
    public async Task TheScoreIsFromWhitesPointOfViewWhateverSideIsToMove()
    {
        // The engine scores from the side to move: +20 for Black is -20 for White.
        var engine = new ScriptedUciEngine().Answer(AfterE4, "", new UciSearch(20, "c7c5") { Line = ["c7c5", "g1f3"] });
        await using var analyzer = new StockfishAnalyzer(engine, depth: 12);

        var analysis = await analyzer.AnalyzePositionAsync(AfterE4, plies: 6, CancellationToken.None);

        Assert.Equal(-20, analysis!.ScoreCentipawns);
        Assert.Equal(["c5", "Nf3"], analysis.Line);
    }

    [Fact]
    public async Task AMoveTheRulesDoNotAcceptEndsTheLineInsteadOfFailingTheAnalysis()
    {
        var engine = new ScriptedUciEngine().Answer(StartFen, "", new UciSearch(30, "e2e4") { Line = ["e2e4", "e2e4", "g1f3"] });
        await using var analyzer = new StockfishAnalyzer(engine, depth: 12);

        var analysis = await analyzer.AnalyzePositionAsync(StartFen, plies: 6, CancellationToken.None);

        Assert.Equal(30, analysis!.ScoreCentipawns);
        Assert.Equal(["e4"], analysis.Line);
    }

    [Fact]
    public async Task AMatedPositionHasAScoreAndNoLineAndIsNotSentToTheEngine()
    {
        var engine = new ScriptedUciEngine();
        await using var analyzer = new StockfishAnalyzer(engine, depth: 12);

        var analysis = await analyzer.AnalyzePositionAsync(BlackIsMated, plies: 6, CancellationToken.None);

        Assert.Equal(-1000, analysis!.ScoreCentipawns); // White to move and mated
        Assert.Empty(analysis.Line);
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task NoPliesAskedMeansNoLine()
    {
        var engine = new ScriptedUciEngine().Answer(StartFen, "", new UciSearch(30, "e2e4") { Line = ["e2e4"] });
        await using var analyzer = new StockfishAnalyzer(engine, depth: 12);

        var analysis = await analyzer.AnalyzePositionAsync(StartFen, plies: 0, CancellationToken.None);

        Assert.Empty(analysis!.Line);
    }

    [Fact]
    public async Task TheNoOpAnalyzerHasNothingToSay()
    {
        IPositionAnalyzer none = new NoOpMoveQualityAnalyzer();

        Assert.False(none.IsAvailable);
        Assert.Null(await none.AnalyzePositionAsync(StartFen, 6, CancellationToken.None));
    }

    /// <summary>A record holds its line by reference, so two analyses are compared by score and by the moves of the line.</summary>
    private sealed class PositionComparer : IEqualityComparer<PositionAnalysis?>
    {
        public static readonly PositionComparer Instance = new();

        public bool Equals(PositionAnalysis? x, PositionAnalysis? y) =>
            x is not null && y is not null && x.ScoreCentipawns == y.ScoreCentipawns && x.Line.SequenceEqual(y.Line);

        public int GetHashCode(PositionAnalysis? obj) => obj?.ScoreCentipawns ?? 0;
    }
}
