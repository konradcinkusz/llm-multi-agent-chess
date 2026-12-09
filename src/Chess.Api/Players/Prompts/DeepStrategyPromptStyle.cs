using System.Globalization;

namespace Chess.Api.Players.Prompts;

/// <summary>
/// A deeper strategy style: the model compares three legal candidates, challenges each with a likely reply and risk, and keeps
/// its decision, expected reply and re-plan trigger between moves. Every assessment is the model's own text; there is no engine
/// evaluation. One conversation per move.
/// </summary>
public sealed class DeepStrategyPromptStyle : IPromptStyle
{
    public const int FieldLimit = 250;

    public const int CandidatesLimit = 600;

    public const int JournalEntries = 3;

    public const int JournalEntryLimit = 240;

    private const string StrategyLabel = "Strategy:";
    private const string CandidatesLabel = "Candidates:";
    private const string PlanLabel = "Plan:";
    private const string ExpectLabel = "Expect:";
    private const string WatchLabel = "Watch:";
    private const string TriggerLabel = "Trigger:";
    private const string MoveLabel = "Move:";
    private const string NotesHeader = "Your deep-strategy notes from move ";
    private const string JournalHeader = "Your earlier deep decisions, newest first:";
    private const string JournalMarker = "- move ";

    private const string Lines =
        "`Strategy: <the long-term aim>`, " +
        "`Candidates: <three legal moves, each with a likely reply and risk>`, " +
        "`Plan: <the chosen continuation and why>`, `Expect: <the opponent's most likely reply>`, " +
        "`Watch: <the active threats to keep in mind>`, `Trigger: <what would make you abandon the plan>` and `Move: <SAN>`";

    private const string Answer =
        "Answer with a short analysis. If notes are present, compare the opponent's actual move with Expect and decide whether " +
        "the old plan still holds; say keep, adjust or abandon. Examine three legal candidates. For each candidate, trace a likely " +
        "opponent reply and identify the main risk. Challenge attractive-looking moves before choosing. End your reply with seven " +
        "lines, each on one line: " + Lines + ".";

    public string Id => "deep-strategy";

    public string DisplayName => "Deep strategy";

    public string Description =>
        "As strategy, plus three challenged candidates, a likely reply and risk for each, and an explicit trigger for abandoning " +
        "the chosen continuation. One conversation per move.";

    public bool PerMoveConversation => true;

    public string SystemPrompt =>
        BoardText.Goal + " Keep a long-term strategy between moves, but do not become anchored to it. Compare the opponent's " +
        "actual move with your previous expectation, examine three legal candidates and challenge each with a likely reply and " +
        "risk. Choose one continuation and state what would make you abandon it. " +
        "End every reply with: " + Lines + ".";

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
            "End your reply with seven lines, each on one line: " + Lines + ".");

    public string MoveText(string reply) => ThinkPromptStyle.LastValue(reply, MoveLabel) ?? reply;

    public string? PlanOf(string reply) => Field(reply, PlanLabel, FieldLimit);

    /// <summary>
    /// Carries the complete latest decision. Fields omitted from an otherwise structured reply retain their previous value, so a
    /// partial answer cannot erase the player's memory. A short journal records the last decisions without unbounded growth.
    /// </summary>
    public string? Remember(string reply, string? previous, MoveRequest request)
    {
        var strategy = Field(reply, StrategyLabel, FieldLimit);
        var candidates = Field(reply, CandidatesLabel, CandidatesLimit);
        var plan = Field(reply, PlanLabel, FieldLimit);
        var expect = Field(reply, ExpectLabel, FieldLimit);
        var watch = Field(reply, WatchLabel, FieldLimit);
        var trigger = Field(reply, TriggerLabel, FieldLimit);
        if (strategy is null && candidates is null && plan is null && expect is null && watch is null && trigger is null)
        {
            return previous;
        }

        var before = Notes.Parse(previous);
        var journal = before.Journal;
        if (before.Plan is not null)
        {
            var prior = $"{before.Plan} | trigger: {before.Trigger ?? "not stated"}";
            journal = [$"{JournalMarker}{before.Move}: {Cap(prior, JournalEntryLimit)}", .. journal];
        }

        var lines = new List<string> { $"{NotesHeader}{MoveNumber(request)}:" };
        AddField(lines, StrategyLabel, strategy ?? before.Strategy);
        AddField(lines, CandidatesLabel, candidates ?? before.Candidates);
        AddField(lines, PlanLabel, plan ?? before.Plan);
        AddField(lines, ExpectLabel, expect ?? before.Expect);
        AddField(lines, WatchLabel, watch ?? before.Watch);
        AddField(lines, TriggerLabel, trigger ?? before.Trigger);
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

    private static string? Field(string reply, string label, int limit)
    {
        var value = ThinkPromptStyle.LastValue(reply, label);
        return string.IsNullOrEmpty(value) ? null : Cap(value, limit);
    }

    private static string Cap(string text, int limit) => text.Length <= limit ? text : text[..limit];

    private static int MoveNumber(MoveRequest request)
    {
        var fields = request.Fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length >= 6 && int.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : request.HistorySan.Count / 2 + 1;
    }

    private sealed record Notes(
        string Move,
        string? Strategy,
        string? Candidates,
        string? Plan,
        string? Expect,
        string? Watch,
        string? Trigger,
        IReadOnlyList<string> Journal)
    {
        public static Notes Parse(string? text)
        {
            string move = "?";
            string? strategy = null, candidates = null, plan = null, expect = null, watch = null, trigger = null;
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
                else if (line.StartsWith(CandidatesLabel, StringComparison.Ordinal))
                {
                    candidates = line[CandidatesLabel.Length..].Trim();
                }
                else if (line.StartsWith(PlanLabel, StringComparison.Ordinal))
                {
                    plan = line[PlanLabel.Length..].Trim();
                }
                else if (line.StartsWith(ExpectLabel, StringComparison.Ordinal))
                {
                    expect = line[ExpectLabel.Length..].Trim();
                }
                else if (line.StartsWith(WatchLabel, StringComparison.Ordinal))
                {
                    watch = line[WatchLabel.Length..].Trim();
                }
                else if (line.StartsWith(TriggerLabel, StringComparison.Ordinal))
                {
                    trigger = line[TriggerLabel.Length..].Trim();
                }
            }

            return new Notes(move, strategy, candidates, plan, expect, watch, trigger, journal);
        }
    }
}
