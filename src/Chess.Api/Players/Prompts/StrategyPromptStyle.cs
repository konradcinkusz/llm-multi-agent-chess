using System.Globalization;

namespace Chess.Api.Players.Prompts;

/// <summary>
/// The strategy style (03 §14.2): the board style's position, the notes the model wrote on its last move (a long-term strategy,
/// a plan of its next moves, the reply it expected and the threats to watch), the opponent's actual last move, and the model's
/// earlier plans. The model checks its notes against that move, then writes new notes and one move. Every note is the model's
/// own text: no engine help. One conversation per move.
/// </summary>
public sealed class StrategyPromptStyle : IPromptStyle
{
    /// <summary>The longest strategy, plan, expectation or watch note carried into the next prompt, in characters.</summary>
    public const int FieldLimit = 250;

    /// <summary>How many earlier plans the notes keep.</summary>
    public const int JournalEntries = 4;

    /// <summary>The longest earlier plan kept, in characters.</summary>
    public const int JournalEntryLimit = 120;

    private const string StrategyLabel = "Strategy:";
    private const string PlanLabel = "Plan:";
    private const string ExpectLabel = "Expect:";
    private const string WatchLabel = "Watch:";
    private const string MoveLabel = "Move:";
    private const string NotesHeader = "Your notes from move ";
    private const string JournalHeader = "Your earlier plans, newest first:";
    private const string JournalMarker = "- move ";

    private const string Lines =
        "`Strategy: <your long-term aim>`, `Plan: <your next three to five moves, as you intend them>`, " +
        "`Expect: <your opponent's most likely reply>`, `Watch: <the threats against you to keep in mind>` and `Move: <SAN>`";

    private const string Answer =
        "Answer with a short analysis. If you have notes, say first whether they still hold after your opponent's last move: " +
        "keep, adjust or abandon them. End your reply with five lines, each on one line: " + Lines + ".";

    public string Id => "strategy";

    public string DisplayName => "Strategy notes";

    public string Description =>
        "As board, plus the model's own notes carried between moves: a strategy, a plan of its next moves, the reply it " +
        "expected and the threats to watch, checked against the opponent's move. One conversation per move.";

    public bool PerMoveConversation => true;

    public string SystemPrompt =>
        BoardText.Goal + " You keep notes between moves: a long-term strategy, a plan of your next moves, the reply you expect " +
        "and the threats to watch. Check them against your opponent's last move before you choose, and change a plan that no " +
        "longer works. End your reply with five lines: `Strategy: <one sentence>`, `Plan: <your next moves>`, " +
        "`Expect: <one move>`, `Watch: <one sentence>` and `Move: <one move in standard algebraic notation (SAN)>`.";

    /// <summary>The move prompt. <paramref name="plan"/> is the notes text <see cref="Remember"/> returned, or null on the first move.</summary>
    public string Build(MoveRequest request, string? plan)
    {
        var lines = BoardText.Describe(request, plan: null).ToList();
        if (plan is not null)
        {
            var notes = plan.Split('\n').ToList();
            if (request.HistorySan.Count > 0)
            {
                notes.Add($"Your opponent's last move: {request.HistorySan[^1]}");
            }

            lines.InsertRange(1, notes);
        }

        lines.Add(Answer);
        return string.Join('\n', lines);
    }

    public string Corrective(string? rejectedMove, IReadOnlyList<string> legalSan) =>
        string.Join('\n',
            rejectedMove is null ? "No move was received." : $"'{rejectedMove}' is not a legal move.",
            $"Legal moves: {string.Join(", ", legalSan)}",
            "End your reply with five lines, each on one line: " + Lines + ".");

    /// <summary>The text after the last <c>Move:</c> line. With no such line the whole reply is read, so a bare SAN still counts.</summary>
    public string MoveText(string reply) => ThinkPromptStyle.LastValue(reply, MoveLabel) ?? reply;

    /// <summary>The text after the last <c>Plan:</c> line, capped at <see cref="FieldLimit"/> characters; null when there is none.</summary>
    public string? PlanOf(string reply) => Field(reply, PlanLabel);

    /// <summary>
    /// The notes for the next move: the reply's four lines under the number of the move they were written on, then the earlier
    /// plans. A strategy the reply does not restate is kept. A reply with none of the four lines leaves the notes as they were.
    /// </summary>
    public string? Remember(string reply, string? previous, MoveRequest request)
    {
        var strategy = Field(reply, StrategyLabel);
        var plan = Field(reply, PlanLabel);
        var expect = Field(reply, ExpectLabel);
        var watch = Field(reply, WatchLabel);
        if (strategy is null && plan is null && expect is null && watch is null)
        {
            return previous;
        }

        var before = Notes.Parse(previous);
        var journal = before.Journal;
        if (before.Plan is not null)
        {
            journal = [$"{JournalMarker}{before.Move}: {Cap(before.Plan, JournalEntryLimit)}", .. journal];
        }

        var lines = new List<string> { $"{NotesHeader}{MoveNumber(request)}:" };
        AddField(lines, StrategyLabel, strategy ?? before.Strategy);
        AddField(lines, PlanLabel, plan);
        AddField(lines, ExpectLabel, expect);
        AddField(lines, WatchLabel, watch);
        if (journal.Count > 0)
        {
            lines.Add(JournalHeader);
            lines.AddRange(journal.Take(JournalEntries));
        }

        return string.Join('\n', lines);
    }

    private static void AddField(List<string> lines, string label, string? value)
    {
        if (value is not null)
        {
            lines.Add($"{label} {value}");
        }
    }

    private static string? Field(string reply, string label)
    {
        var value = ThinkPromptStyle.LastValue(reply, label);
        return string.IsNullOrEmpty(value) ? null : Cap(value, FieldLimit);
    }

    private static string Cap(string text, int limit) => text.Length <= limit ? text : text[..limit];

    /// <summary>The full-move number of the position, from the FEN's last field; from the game's length when the FEN has none.</summary>
    private static int MoveNumber(MoveRequest request)
    {
        var fields = request.Fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length >= 6 && int.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : request.HistorySan.Count / 2 + 1;
    }

    /// <summary>The notes text read back. Every line of it was written by <see cref="Remember"/>, so each starts with a known label.</summary>
    private sealed record Notes(string Move, string? Strategy, string? Plan, IReadOnlyList<string> Journal)
    {
        public static Notes Parse(string? text)
        {
            string move = "?";
            string? strategy = null, plan = null;
            var journal = new List<string>();
            var inJournal = false;
            foreach (var line in text?.Split('\n') ?? [])
            {
                if (inJournal)
                {
                    journal.Add(line);
                }
                else if (line == JournalHeader)
                {
                    inJournal = true;
                }
                else if (line.StartsWith(NotesHeader, StringComparison.Ordinal))
                {
                    move = line[NotesHeader.Length..].TrimEnd(':');
                }
                else if (line.StartsWith(StrategyLabel, StringComparison.Ordinal))
                {
                    strategy = line[StrategyLabel.Length..].Trim();
                }
                else if (line.StartsWith(PlanLabel, StringComparison.Ordinal))
                {
                    plan = line[PlanLabel.Length..].Trim();
                }
            }

            return new Notes(move, strategy, plan, journal);
        }
    }
}
