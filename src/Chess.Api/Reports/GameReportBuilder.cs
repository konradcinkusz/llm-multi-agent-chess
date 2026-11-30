using System.Globalization;
using System.Text;

namespace Chess.Api.Reports;

/// <summary>
/// The report as Markdown (a GitHub comment). Pure: the same facts and commentary give the same text. Cost is shown beside
/// the result and never enters it (RATING.md §8).
/// </summary>
public static class GameReportBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <param name="commentary">The commentary text, or null when there is none.</param>
    /// <param name="commentaryNote">Who wrote the commentary, or why there is none; shown in the footer.</param>
    public static string Markdown(GameReportFacts f, string? commentary, string? commentaryNote)
    {
        var sb = new StringBuilder();
        sb.Append("### ").Append(Escape(f.White.Player)).Append(" vs ").Append(Escape(f.Black.Player)).Append(": ")
            .AppendLine(ResultText(f.Result));
        sb.AppendLine(DescribeEnd(f)).AppendLine();

        sb.AppendLine("| | White | Black |").AppendLine("|---|---|---|");
        Row(sb, "Player", $"`{f.White.Player}`", $"`{f.Black.Player}`");
        if (f.EngineScored)
        {
            Row(sb, "Average centipawn loss", Cpl(f.White), Cpl(f.Black));
            Row(sb, "Best moves (0 cp)", $"{f.White.Best} of {f.White.Analysed}", $"{f.Black.Best} of {f.Black.Analysed}");
            Row(sb, $"Inaccuracies ({GameReportFacts.InaccuracyFrom}-{GameReportFacts.MistakeFrom - 1} cp)",
                f.White.Inaccuracies, f.Black.Inaccuracies);
            Row(sb, $"Mistakes ({GameReportFacts.MistakeFrom}-{GameReportFacts.BlunderFrom - 1} cp)", f.White.Mistakes, f.Black.Mistakes);
            Row(sb, $"Blunders ({GameReportFacts.BlunderFrom}+ cp)", f.White.Blunders, f.Black.Blunders);
        }

        Row(sb, "Time per move (average / slowest)", Seconds(f.White), Seconds(f.Black));
        Row(sb, "Cost", Cost(f.White), Cost(f.Black));
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(commentary))
        {
            sb.AppendLine("**Commentary**").AppendLine().AppendLine(commentary.Trim()).AppendLine();
        }

        if (f.Worst.Count > 0)
        {
            sb.AppendLine("**Costliest moves**").AppendLine()
                .AppendLine("| Move | Played | Engine's choice | Loss |").AppendLine("|---|---|---|---|");
            foreach (var m in f.Worst)
            {
                sb.Append("| ").Append(MoveLabel(m.Ply)).Append(' ').Append(m.San).Append(" (").Append(m.Color).Append(") | `")
                    .Append(m.San).Append("` | ").Append(m.BestSan is null ? "-" : $"`{m.BestSan}`").Append(" | ")
                    .Append(m.CentipawnLoss.ToString(Inv)).AppendLine(" cp |");
            }

            sb.AppendLine();

            var seen = f.Worst.Where(m => m.Detail is not null).ToList();
            if (seen.Count > 0)
            {
                sb.AppendLine("**What the engine saw**").AppendLine();
                foreach (var m in seen)
                {
                    var d = m.Detail!;
                    sb.Append("- **").Append(MoveLabel(m.Ply)).Append(' ').Append(m.San).Append("** (").Append(m.Color).Append("): ")
                        .Append(LineText.Eval(d.EvalBefore)).Append(" before the move, ").Append(LineText.Eval(d.EvalAfter)).AppendLine(" after it");
                    if (d.BestLine.Length > 0)
                    {
                        sb.Append("  - engine's line: `").Append(d.BestLine).AppendLine("`");
                    }

                    if (d.ReplyLine.Length > 0)
                    {
                        sb.Append("  - after the move played: `").Append(d.ReplyLine).AppendLine("`");
                    }
                }

                sb.AppendLine();
            }
        }

        sb.AppendLine(Execution(f)).AppendLine();
        sb.Append(Footer(f, commentaryNote));
        // The same text on every system: AppendLine writes the platform's line break.
        return sb.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd() + "\n";
    }

    /// <summary>"12." for White's ply 23 and "12..." for Black's ply 24: the move number, not the ply.</summary>
    public static string MoveLabel(int ply) => ply % 2 == 1 ? $"{(ply + 1) / 2}." : $"{ply / 2}...";

    private static string ResultText(string result) => result switch
    {
        "1-0" => "White wins",
        "0-1" => "Black wins",
        "1/2-1/2" => "draw",
        _ => result,
    };

    private static string DescribeEnd(GameReportFacts f)
    {
        var moves = (f.Plies + 1) / 2;
        var how = string.IsNullOrEmpty(f.Termination) ? "" : $" ({f.Termination.Replace('_', ' ')})";
        return $"Result `{f.Result}`{how} after {moves.ToString(Inv)} {(moves == 1 ? "move" : "moves")} ({f.Plies.ToString(Inv)} plies).";
    }

    private static string Cpl(SideFacts s) => s.AverageCpl is { } v ? v.ToString("0", Inv) : "-";

    private static string Seconds(SideFacts s) =>
        s.Moves == 0 ? "-" : $"{s.AverageSeconds.ToString("0.0", Inv)} s / {s.SlowestSeconds.ToString("0.0", Inv)} s";

    private static string Cost(SideFacts s)
    {
        if (s.Usage is not { AiCredits: { } credits })
        {
            return "-";
        }

        var usd = s.Usage.EstimatedUsd is { } d ? $" (about ${d.ToString("0.00", Inv)})" : "";
        return $"{credits.ToString("0.0", Inv)} credits{usd}";
    }

    private static string Execution(GameReportFacts f)
    {
        var parts = new List<string>();
        if (f.Rejected == 0)
        {
            parts.Add("Every reply was accepted at the first try.");
        }
        else
        {
            var kinds = f.Timeouts > 0 ? $" ({f.Timeouts.ToString(Inv)} of them timeouts)" : "";
            parts.Add($"{f.Rejected.ToString(Inv)} attempt(s) were rejected{kinds}; each move was played on a later attempt.");
        }

        var scored = f.White.Analysed + f.Black.Analysed;
        if (f.EngineScored && scored < f.Plies)
        {
            parts.Add($"Stockfish had scored {scored.ToString(Inv)} of {f.Plies.ToString(Inv)} moves when this was written.");
        }

        if (f.Usage?.TotalAiCredits is { } total)
        {
            parts.Add($"Cost of the two players together: {total.ToString("0.0", Inv)} credits"
                + (f.Usage.TotalEstimatedUsd is { } usd ? $" (about ${usd.ToString("0.00", Inv)})" : "") + ".");
        }

        return string.Join(' ', parts);
    }

    private static string Footer(GameReportFacts f, string? note)
    {
        var engine = f.EngineScored
            ? "Centipawn loss is Stockfish's, per move, capped at 1000. "
            : "No Stockfish scores for this game, so there are no centipawn figures. ";
        return $"<sub>{engine}Cost is shown beside the result and never enters the rating.{(note is null ? "" : " " + note)}</sub>";
    }

    private static void Row(StringBuilder sb, string label, object white, object black) =>
        sb.Append("| ").Append(label).Append(" | ").Append(Convert.ToString(white, Inv)).Append(" | ")
            .Append(Convert.ToString(black, Inv)).AppendLine(" |");

    /// <summary>A pipe would break the table, so it is escaped.</summary>
    private static string Escape(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);
}
