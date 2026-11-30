using System.Globalization;
using System.Text;
using Chess.Llm;
using Microsoft.Extensions.Options;

namespace Chess.Api.Reports;

/// <summary>
/// Asks one model for a short commentary on a finished game. The model is given the figures and the PGN and nothing else, and
/// is told to state only what they show. A reply that does not come (no login, a timeout, an error) gives no commentary and a
/// note that says why: the report goes out without it.
/// </summary>
public sealed class ReportCommentator(ILlmGateway gateway, IOptions<ReportOptions> options, ILogger<ReportCommentator> logger)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <returns>The commentary (null when there is none) and the note for the footer.</returns>
    public async Task<(string? Text, string Note)> WriteAsync(GameReportFacts facts, CancellationToken ct)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Model))
        {
            return (null, "No commentary: no model is configured (Arena:Reports:Model).");
        }

        if (gateway.Status.State is not (LlmGatewayState.Ready or LlmGatewayState.Fake))
        {
            return (null, $"No commentary: the model gateway is not ready ({gateway.Status.Detail}).");
        }

        try
        {
            await using var conversation = await gateway.StartConversationAsync(
                new LlmConversationOptions(settings.Model, SystemPrompt(settings.Language), settings.CommentaryTimeout,
                    settings.ReasoningEffort), ct);
            var reply = await conversation.AskAsync(Prompt(facts), ct);
            var text = reply.Text.Trim();
            return text.Length == 0
                ? (null, $"No commentary: `{settings.Model}` sent an empty reply.")
                : (text, $"Commentary by `{settings.Model}` from the figures and the moves above; it is not an engine verdict.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The commentary for game {GameId} could not be written", facts.GameId);
            return (null, $"No commentary: `{settings.Model}` did not answer ({ex.GetType().Name}).");
        }
    }

    /// <summary>The instructions: a commentator who may only use what the prompt gives.</summary>
    public static string SystemPrompt(string language) =>
        "You comment on finished chess games between language models for a live broadcast. " +
        "Use only the figures and the moves you are given. Do not invent engine lines, evaluations or moves that are not in the PGN. " +
        $"Write in {language}, 80 to 140 words, as plain prose: no headings, no lists, no Markdown. " +
        "Say which side played better and why, as the figures show it, and name the turning point from the costliest moves. " +
        "Mention timeouts or slow moves only if the figures contain them. " +
        "Where the engine's evaluation and line are given for a move, you may describe them, but never add lines of your own.";

    /// <summary>The figures and the PGN, as text.</summary>
    public static string Prompt(GameReportFacts f)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"White: {f.White.Player}").AppendLine($"Black: {f.Black.Player}")
            .AppendLine($"Result: {f.Result}" + (f.Termination is null ? "" : $" by {f.Termination}") + $", {f.Plies.ToString(Inv)} plies");
        foreach (var side in new[] { f.White, f.Black })
        {
            sb.Append($"{side.Color}: ");
            sb.Append(side.AverageCpl is { } cpl
                ? $"average centipawn loss {cpl.ToString("0", Inv)}, best moves {side.Best}/{side.Analysed}, inaccuracies {side.Inaccuracies}, mistakes {side.Mistakes}, blunders {side.Blunders}; "
                : "no engine scores; ");
            sb.AppendLine($"time per move {side.AverageSeconds.ToString("0.0", Inv)} s on average, {side.SlowestSeconds.ToString("0.0", Inv)} s at the slowest");
        }

        if (f.Worst.Count > 0)
        {
            sb.AppendLine("Costliest moves (move number, side, move played, loss in centipawns, engine's choice):");
            foreach (var m in f.Worst)
            {
                sb.AppendLine($"- {GameReportBuilder.MoveLabel(m.Ply)} {m.Color} {m.San}, {m.CentipawnLoss.ToString(Inv)} cp, engine preferred {m.BestSan ?? "-"}");
                if (m.Detail is { } d)
                {
                    sb.AppendLine($"    evaluation: {LineText.Eval(d.EvalBefore)} before the move, {LineText.Eval(d.EvalAfter)} after it");
                    if (d.BestLine.Length > 0)
                    {
                        sb.AppendLine($"    engine's line: {d.BestLine}");
                    }

                    if (d.ReplyLine.Length > 0)
                    {
                        sb.AppendLine($"    after the move played: {d.ReplyLine}");
                    }
                }
            }
        }

        sb.AppendLine($"Rejected attempts: {f.Rejected.ToString(Inv)} (timeouts: {f.Timeouts.ToString(Inv)}).");
        if (!string.IsNullOrWhiteSpace(f.Pgn))
        {
            sb.AppendLine().AppendLine("PGN:").AppendLine(f.Pgn.Trim());
        }

        return sb.ToString();
    }
}
