using System.Text.RegularExpressions;

namespace Chess.Web.Components.Pages.Broadcast;

/// <summary>
/// The notes a <c>~strategy</c> player wrote with its last legal move: the lines <c>Strategy:</c>, <c>Plan:</c>, <c>Expect:</c> and
/// <c>Watch:</c> of its reply (03 §14.2). The reading follows the one of the prompt style: the value after the last line that starts
/// with the label, with a list marker and Markdown emphasis taken off, and the same limit as the style keeps.
/// </summary>
public sealed partial record StrategyNotes(string? Strategy, string? Plan, string? Expect, string? Watch)
{
    /// <summary>The longest a line is kept, as in the prompt style (<c>StrategyPromptStyle.FieldLimit</c>).</summary>
    public const int FieldLimit = 250;

    private static readonly char[] Decoration = [' ', '\t', '-', '*', '_', '>'];

    /// <summary>The notes of a reply, or null when it has none of the four lines (a bare move, or no reply).</summary>
    public static StrategyNotes? Parse(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return null;
        }

        var notes = new StrategyNotes(
            LastValue(reply, "Strategy:"), LastValue(reply, "Plan:"), LastValue(reply, "Expect:"), LastValue(reply, "Watch:"));
        return notes.Strategy is null && notes.Plan is null && notes.Expect is null && notes.Watch is null ? null : notes;
    }

    private static string? LastValue(string reply, string label)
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

        return string.IsNullOrEmpty(value) ? null : value.Length <= FieldLimit ? value : value[..FieldLimit];
    }

    [GeneratedRegex(@"^\d+\.\s*", RegexOptions.CultureInvariant)]
    private static partial Regex ListNumber();
}
