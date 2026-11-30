namespace Chess.Api.Reports;

/// <summary>Bound from <c>Arena:Reports</c>: the game report that the reporter posts after each broadcast game.</summary>
public sealed class ReportOptions
{
    /// <summary>The model that writes the commentary. Empty turns the commentary off: the report is then the figures alone.</summary>
    public string Model { get; set; } = "claude-sonnet-4-6";

    /// <summary>The reasoning effort of the commentary reply; null leaves the model's default.</summary>
    public string? ReasoningEffort { get; set; }

    /// <summary>The language of the commentary.</summary>
    public string Language { get; set; } = "English";

    /// <summary>How long a reply may take before the report goes out without commentary.</summary>
    public TimeSpan CommentaryTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long after a game ends the report waits for Stockfish to score its moves. After this the report goes out with the
    /// moves that were scored, and says how many.
    /// </summary>
    public TimeSpan AnalysisWait { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>How many of the worst moves the report lists.</summary>
    public int WorstMoves { get; set; } = 5;

    /// <summary>
    /// How many plies of the engine's line the report shows for each of the worst moves, before the move and after it. Stockfish
    /// is asked about two positions per move, at the depth of <c>Analysis:Depth</c>. 0 leaves the lines out.
    /// </summary>
    public int LinePlies { get; set; } = 6;
}
