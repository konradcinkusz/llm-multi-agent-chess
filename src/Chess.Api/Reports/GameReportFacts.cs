using Chess.Api.Contracts;
using Chess.Api.Persistence.Entities;

namespace Chess.Api.Reports;

/// <summary>An attempt the engine did not accept: only its kind matters to the report.</summary>
public sealed record RejectedAttempt(int Ply, string? Kind);

/// <summary>One side of a game, in figures.</summary>
public sealed record SideFacts(string Color, string Player, int Moves, int Analysed, double? AverageCpl, int Best,
    int Inaccuracies, int Mistakes, int Blunders, double AverageSeconds, double SlowestSeconds, SideUsageDto? Usage);

/// <summary>
/// What the engine made of a costly move: how the position stood before it and after it (centipawns from White's point of view),
/// its line before the move (what it would have played), and its line after the move (how the move is punished). Lines are text
/// with move numbers.
/// </summary>
public sealed record MoveDetail(int EvalBefore, string BestLine, int EvalAfter, string ReplyLine);

/// <summary>A move the engine scored as costly; <see cref="Detail"/> is there when the engine could be asked about its position.</summary>
public sealed record MistakeFact(int Ply, string Color, string San, int CentipawnLoss, string? BestSan, MoveDetail? Detail = null);

/// <summary>Everything the report states, computed from stored data and nothing else.</summary>
public sealed record GameReportFacts(Guid GameId, string Result, string? Termination, int Plies, string? Pgn,
    SideFacts White, SideFacts Black, IReadOnlyList<MistakeFact> Worst, int Rejected, int Timeouts,
    bool EngineScored, GameUsageDto? Usage)
{
    /// <summary>The loss in centipawns at which a move counts as an inaccuracy, a mistake and a blunder.</summary>
    public const int InaccuracyFrom = 50;
    public const int MistakeFrom = 100;
    public const int BlunderFrom = 300;

    public static GameReportFacts From(GameEntity game, IReadOnlyList<MoveEntity> moves, IReadOnlyList<RejectedAttempt> rejected,
        GameUsageDto? usage, int worstMoves)
    {
        var scored = moves.Where(m => m.CentipawnLoss is not null).ToList();
        var worst = scored
            .Where(m => m.CentipawnLoss >= InaccuracyFrom)
            .OrderByDescending(m => m.CentipawnLoss)
            .ThenBy(m => m.Ply)
            .Take(Math.Max(0, worstMoves))
            .Select(m => new MistakeFact(m.Ply, m.Color, m.San, m.CentipawnLoss!.Value, m.BestSan))
            .ToList();

        return new GameReportFacts(game.Id, game.Result, game.Termination, moves.Count, game.Pgn,
            Side("white", game.WhiteModel, moves, usage?.White),
            Side("black", game.BlackModel, moves, usage?.Black),
            worst, rejected.Count, rejected.Count(r => r.Kind == "timeout"), scored.Count > 0, usage);
    }

    private static SideFacts Side(string color, string player, IReadOnlyList<MoveEntity> moves, SideUsageDto? usage)
    {
        var own = moves.Where(m => m.Color == color).ToList();
        var scored = own.Where(m => m.CentipawnLoss is not null).Select(m => m.CentipawnLoss!.Value).ToList();
        return new SideFacts(color, player, own.Count, scored.Count,
            scored.Count == 0 ? null : scored.Average(),
            scored.Count(c => c == 0),
            scored.Count(c => c is >= InaccuracyFrom and < MistakeFrom),
            scored.Count(c => c is >= MistakeFrom and < BlunderFrom),
            scored.Count(c => c >= BlunderFrom),
            own.Count == 0 ? 0 : own.Average(m => m.LatencyMs) / 1000.0,
            own.Count == 0 ? 0 : own.Max(m => m.LatencyMs) / 1000.0,
            usage);
    }
}
