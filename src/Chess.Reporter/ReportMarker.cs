using System.Text.RegularExpressions;

namespace Chess.Reporter;

/// <summary>
/// The hidden line at the top of every comment. The reporter keeps no state of its own: what was posted is read back from the
/// issue, so a restart, a second machine or a deleted state file never posts a game twice.
/// </summary>
public static partial class ReportMarker
{
    public static string For(Guid gameId) => $"<!-- arena-report:{gameId:D} -->";

    /// <summary>The games that the text of an issue's comments already reports.</summary>
    public static IReadOnlySet<Guid> Parse(string commentsText) =>
        MarkerPattern().Matches(commentsText).Select(m => Guid.Parse(m.Groups[1].Value)).ToHashSet();

    [GeneratedRegex(@"<!-- arena-report:([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}) -->")]
    private static partial Regex MarkerPattern();
}
