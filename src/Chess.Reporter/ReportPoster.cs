using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Chess.Reporter;

/// <summary>
/// One look at the broadcast: every finished game that has no comment yet gets one. The decisions are here, so a test drives them
/// with fakes of the API and of the issue. Nothing is posted twice: the issue itself says which games it has (see <see cref="ReportMarker"/>).
/// </summary>
public sealed class ReportPoster(
    IArenaApi api,
    IIssueComments issue,
    IOptions<ReporterOptions> options,
    TimeProvider clock,
    ILogger<ReportPoster> logger)
{
    private readonly DateTimeOffset startedAt = clock.GetUtcNow();
    private readonly HashSet<Guid> done = [];
    private readonly Dictionary<Guid, int> failures = [];
    private bool warnedNoIssue;

    /// <returns>How many reports were posted (or, in a dry run, written to the log).</returns>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var settings = options.Value;
        if (settings.Issue is null)
        {
            if (!warnedNoIssue)
            {
                logger.LogWarning("Reporter:Issue is not set, so there is no issue to comment on. Nothing will be reported.");
                warnedNoIssue = true;
            }

            return 0;
        }

        var since = settings.Since ?? startedAt;
        var candidates = (await api.BroadcastGameIdsAsync(since, ct)).Where(id => !done.Contains(id)).ToList();
        if (candidates.Count == 0)
        {
            return 0;
        }

        var due = new List<(Guid Id, DateTimeOffset FinishedAt)>();
        foreach (var id in candidates)
        {
            var game = await api.GetGameAsync(id, ct);
            if (game is null || game.State != "finished")
            {
                continue; // still running (or gone): look again at the next tick
            }

            if (!game.Decided || game.FinishedAt is not { } finishedAt || finishedAt < since)
            {
                done.Add(id); // not public, or played before the reporter was asked to start
                continue;
            }

            due.Add((id, finishedAt));
        }

        if (due.Count == 0)
        {
            return 0;
        }

        var reported = await issue.ReportedGamesAsync(ct);
        var posted = 0;
        foreach (var (id, _) in due.OrderBy(d => d.FinishedAt))
        {
            if (reported.Contains(id))
            {
                done.Add(id);
                continue;
            }

            if (await ReportAsync(id, settings, ct))
            {
                posted++;
            }
        }

        return posted;
    }

    private async Task<bool> ReportAsync(Guid id, ReporterOptions settings, CancellationToken ct)
    {
        ReportAnswer answer;
        try
        {
            answer = await api.RequestReportAsync(id, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return Failed(id, settings, $"the report was not received ({ex.GetType().Name}: {ex.Message})");
        }

        if (!answer.Ready)
        {
            logger.LogInformation("The report of game {GameId} is not ready yet: {Detail}", id, answer.Detail);
            return false; // Stockfish has not scored the moves yet: not a failure
        }

        var body = ReportMarker.For(id) + "\n" + answer.Markdown;
        if (settings.DryRun)
        {
            logger.LogInformation("Dry run: the report of game {GameId} would be posted as:\n{Report}", id, body);
            done.Add(id);
            return true;
        }

        try
        {
            await issue.PostAsync(body, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return Failed(id, settings, $"the comment was not posted ({ex.GetType().Name}: {ex.Message})");
        }

        done.Add(id);
        logger.LogInformation("Posted the report of game {GameId} on issue #{Issue}", id, settings.Issue);
        return true;
    }

    private bool Failed(Guid id, ReporterOptions settings, string reason)
    {
        var count = failures.GetValueOrDefault(id) + 1;
        failures[id] = count;
        if (count >= settings.MaxAttempts)
        {
            done.Add(id);
            logger.LogError("Giving up on the report of game {GameId} after {Count} attempts: {Reason}", id, count, reason);
        }
        else
        {
            logger.LogWarning("The report of game {GameId} failed (attempt {Count} of {Max}): {Reason}", id, count, settings.MaxAttempts, reason);
        }

        return false;
    }
}
