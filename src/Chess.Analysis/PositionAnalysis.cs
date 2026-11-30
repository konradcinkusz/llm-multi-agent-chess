namespace Chess.Analysis;

/// <summary>
/// What the engine makes of one position. <see cref="ScoreCentipawns"/> is from White's point of view (a mate is ±1000, as in
/// RATING.md §4); <see cref="Line"/> is the engine's best continuation in SAN, from the side to move, cut to the plies asked for.
/// A position the rules decide (mate, stalemate, a draw) has a score and an empty line.
/// </summary>
public sealed record PositionAnalysis(int ScoreCentipawns, IReadOnlyList<string> Line);

/// <summary>
/// A look at a single position, for the game report: how it stands and how the engine would play on. A separate interface from
/// <see cref="IMoveQualityAnalyzer"/>, so that contract does not change; the Stockfish analyzer implements both.
/// </summary>
public interface IPositionAnalyzer
{
    bool IsAvailable { get; }

    /// <param name="plies">How many plies of the engine's line to return at most.</param>
    /// <returns>The analysis, or null when no engine is available. Throws when the engine fails, like the other analyzer calls.</returns>
    Task<PositionAnalysis?> AnalyzePositionAsync(string fen, int plies, CancellationToken ct);
}
