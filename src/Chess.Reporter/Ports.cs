namespace Chess.Reporter;

/// <summary>What the reporter needs to know about a game, from the API.</summary>
public sealed record GameInfo(string State, string Result, string? Termination, DateTimeOffset? FinishedAt)
{
    /// <summary>A game with a decided result. Interrupted and undecided games (<c>*</c>) have no PGN and are not public.</summary>
    public bool Decided => State == "finished" && Result != "*" && Termination != "interrupted";
}

/// <summary>The answer to a request for a report: the Markdown, or the reason there is none yet.</summary>
public sealed record ReportAnswer(string? Markdown, string Detail)
{
    public bool Ready => Markdown is not null;
}

/// <summary>The arena's API, as far as the reporter reads it.</summary>
public interface IArenaApi
{
    /// <summary>The games of finished broadcast slots, in the schedules that end at or after <paramref name="since"/>.</summary>
    Task<IReadOnlyList<Guid>> BroadcastGameIdsAsync(DateTimeOffset since, CancellationToken ct);

    Task<GameInfo?> GetGameAsync(Guid gameId, CancellationToken ct);

    /// <summary>Asks the API for the game's report. It does not retry: the API asks a model, and a second call costs again.</summary>
    Task<ReportAnswer> RequestReportAsync(Guid gameId, CancellationToken ct);
}

/// <summary>The issue the reports go to.</summary>
public interface IIssueComments
{
    /// <summary>The games that the issue's comments already report (see <see cref="ReportMarker"/>).</summary>
    Task<IReadOnlySet<Guid>> ReportedGamesAsync(CancellationToken ct);

    Task PostAsync(string body, CancellationToken ct);
}
