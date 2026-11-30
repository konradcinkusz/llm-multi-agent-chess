using Chess.Analysis;
using Chess.Api.Catalog;
using Chess.Api.Persistence;
using Chess.Api.Persistence.Entities;
using Chess.Api.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Chess.Api.Reports;

public enum ReportStatus { Ready, NotFound, NotFinished, AnalysisPending }

/// <summary>The report of a game as the reporter posts it: Markdown, and the model that wrote the commentary (null when none did).</summary>
public sealed record GameReportDto(Guid GameId, string Markdown, string? CommentaryModel);

public sealed record ReportOutcome(ReportStatus Status, GameReportDto? Report = null);

/// <summary>
/// Reads a finished game from the database, scores nothing itself (the figures are the ones stored), asks the commentator and
/// builds the Markdown. A game with no decided result is not reported: it has no PGN and is not public.
/// </summary>
public sealed class GameReportService(
    IDbContextFactory<ArenaDbContext> factory,
    ModelCatalog catalog,
    IOptions<CatalogOptions> catalogOptions,
    IOptions<ReportOptions> options,
    IMoveQualityAnalyzer analyzer,
    IPositionAnalyzer positions,
    ReportCommentator commentator,
    TimeProvider clock,
    ILogger<GameReportService> logger)
{
    public async Task<ReportOutcome> BuildAsync(Guid id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
        if (game is null)
        {
            return new ReportOutcome(ReportStatus.NotFound);
        }

        if (game.FinishedAt is null || game.Result == "*")
        {
            return new ReportOutcome(ReportStatus.NotFinished);
        }

        var moves = await db.Moves.AsNoTracking().Where(m => m.GameId == id).OrderBy(m => m.Ply).ToListAsync(ct);
        var settings = options.Value;
        if (analyzer.IsAvailable && moves.Any(m => m.CentipawnLoss is null)
            && clock.GetUtcNow() - game.FinishedAt.Value < settings.AnalysisWait)
        {
            return new ReportOutcome(ReportStatus.AnalysisPending);
        }

        var rejected = await db.MoveAttempts.AsNoTracking()
            .Where(a => a.GameId == id && !a.Legal)
            .Select(a => new RejectedAttempt(a.Ply, a.RejectionKind))
            .ToListAsync(ct);
        var usage = await UsageExtensions.ReadAsync(db, id, catalog, catalogOptions.Value.Cost.UsdPerAiCredit, ct);

        var facts = GameReportFacts.From(game, moves, rejected, usage, settings.WorstMoves);
        facts = facts with { Worst = await WithLinesAsync(facts.Worst, game.StartFen, moves, settings.LinePlies, ct) };
        var (commentary, note) = await commentator.WriteAsync(facts, ct);
        var markdown = GameReportBuilder.Markdown(facts, commentary, note);
        return new ReportOutcome(ReportStatus.Ready,
            new GameReportDto(id, markdown, commentary is null ? null : settings.Model));
    }

    /// <summary>
    /// Asks Stockfish about the position before and after each costly move: the evaluation and the line it would play. A report
    /// without them is still a report: when the engine is not there, or fails once, the moves keep the figures they have.
    /// </summary>
    private async Task<IReadOnlyList<MistakeFact>> WithLinesAsync(IReadOnlyList<MistakeFact> worst, string startFen,
        IReadOnlyList<MoveEntity> moves, int plies, CancellationToken ct)
    {
        if (worst.Count == 0 || plies <= 0 || !positions.IsAvailable)
        {
            return worst;
        }

        var result = new List<MistakeFact>(worst.Count);
        var engineFailed = false;
        foreach (var move in worst)
        {
            var before = move.Ply == 1 ? startFen : moves.FirstOrDefault(m => m.Ply == move.Ply - 1)?.FenAfter;
            var after = moves.FirstOrDefault(m => m.Ply == move.Ply)?.FenAfter;
            MoveDetail? detail = null;
            if (!engineFailed && before is not null && after is not null)
            {
                try
                {
                    var best = await positions.AnalyzePositionAsync(before, plies, ct);
                    var reply = await positions.AnalyzePositionAsync(after, plies, ct);
                    if (best is not null && reply is not null)
                    {
                        detail = new MoveDetail(best.ScoreCentipawns, LineText.Format(before, best.Line),
                            reply.ScoreCentipawns, LineText.Format(after, reply.Line));
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    // One failure (a hung search is cut after UciTimeouts.Search) ends the asking: the rest would wait as long.
                    engineFailed = true;
                    logger.LogWarning(ex, "Stockfish could not analyse a costly move (ply {Ply}); the report goes out without lines", move.Ply);
                }
            }

            result.Add(move with { Detail = detail });
        }

        return result;
    }
}
