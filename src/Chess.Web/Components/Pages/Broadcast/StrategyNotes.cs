using System.Text.RegularExpressions;

namespace Chess.Web.Components.Pages.Broadcast;

/// <summary>
/// The notes a strategy player wrote with its last legal move. The reading follows the prompt styles: the value after the last line that starts
/// with the label, with a list marker and Markdown emphasis taken off, and the same limit as the style keeps.
/// </summary>
public sealed partial record StrategyNotes(
    string? Strategy,
    string? Plan,
    string? Expect,
    string? Watch,
    string? Candidates = null,
    string? Trigger = null)
{
    /// <summary>The longest a line is kept, as in the prompt style (<c>StrategyPromptStyle.FieldLimit</c>).</summary>
    public const int FieldLimit = 250;

    public const int CandidatesLimit = 600;

    private static readonly char[] Decoration = [' ', '\t', '-', '*', '_', '>'];

    /// <summary>The notes of a reply, or null when it has none of the note lines (a bare move, or no reply).</summary>
    public static StrategyNotes? Parse(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return null;
        }

        var notes = new StrategyNotes(
            LastValue(reply, "Strategy:"), LastValue(reply, "Plan:"), LastValue(reply, "Expect:"), LastValue(reply, "Watch:"),
            LastValue(reply, "Candidates:", CandidatesLimit), LastValue(reply, "Trigger:"));
        return notes.Strategy is null && notes.Plan is null && notes.Expect is null && notes.Watch is null &&
            notes.Candidates is null && notes.Trigger is null ? null : notes;
    }

    private static string? LastValue(string reply, string label, int limit = FieldLimit)
    {
        string? value = null;
        foreach (var line in reply.Split('\n'))
        {
            var text = ListNumber().Replace(line.Trim().TrimStart(Decoration), string.Empty).TrimStart(Decoration);
            if (text.StartsWith(label, StringComparison.OrdinalIgnoreCase))
            {
                value = text[label.Length..].Trim(Decoration);
            }
        }

        return string.IsNullOrEmpty(value) ? null : value.Length <= limit ? value : value[..limit];
    }

    [GeneratedRegex(@"^\d+\.\s*", RegexOptions.CultureInvariant)]
    private static partial Regex ListNumber();
}
