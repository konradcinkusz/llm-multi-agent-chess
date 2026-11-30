using System.Globalization;
using Chess.Web.Api;

namespace Chess.Web.Components.Pages.Broadcast;

/// <summary>
/// What the OBS page shows, as plain functions of the data it has: the move tail, the start times, the countdown and the
/// model colours. No state and no I/O, so the rules can be tested without rendering.
/// </summary>
public static class LiveBroadcastView
{
    /// <summary>The provider marks the model list adds to a display name, so a model reads the same twice in a list: " (Anthropic API)".</summary>
    private static readonly string[] ProviderMarks = [" (Anthropic API)"];

    /// <summary>A model's display name without the mark of the provider that supplies it. The stage shows the model, not the provider.</summary>
    public static string WithoutProvider(string displayName)
    {
        foreach (var mark in ProviderMarks)
        {
            if (displayName.EndsWith(mark, StringComparison.Ordinal))
            {
                return displayName[..^mark.Length];
            }
        }

        return displayName;
    }

    /// <summary>
    /// The name of a side on the stage: the model, then its reasoning effort when it has one, then its prompt style (the mode),
    /// joined by dots: "Claude Sonnet 5.5 · medium · Think, then move".
    /// </summary>
    public static string SideName(string modelName, string? effort, string? styleName) =>
        string.Join(" · ", new[] { modelName, effort, styleName }.Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>How many full moves the move tail shows.</summary>
    public const int MoveTailRows = 6;

    /// <summary>The categorical colours of 03 §6.1 for a dark background (the default theme).</summary>
    public static readonly string[] DarkSeries = ["#3987e5", "#d95926", "#199e70", "#c98500", "#d55181", "#008300", "#9085e9", "#e66767"];

    /// <summary>The categorical colours of 03 §6.1 for a light background (<c>?theme=light</c>).</summary>
    public static readonly string[] LightSeries = ["#2a78d6", "#eb6834", "#1baf7a", "#eda100", "#e87ba4", "#008300", "#6250d6", "#e34948"];

    /// <summary>
    /// The countdown of the intermission card: "mm:ss" under an hour, "h:mm:ss" from an hour on, and "a moment" once the
    /// start time has come but the runner has not started the game yet.
    /// </summary>
    public static string CountdownText(TimeSpan left)
    {
        if (left <= TimeSpan.Zero)
        {
            return "a moment";
        }

        // Whole seconds, rounded up, so the card never reads 00:00 before the start.
        left = TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds));
        return left.TotalHours >= 1
            ? ((int)left.TotalHours).ToString(CultureInfo.InvariantCulture) + left.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture)
            : left.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether the start time of a slot in <c>Next</c> is worth showing. Until a game has finished, the times are only the
    /// planner's guess (80 plies at 44 s a game), so they are unknown, except for the game that is about to start. Once a game
    /// before the first one still to play has finished, the times follow what really happened (docs/BROADCAST.md, timing model).
    /// </summary>
    public static bool StartKnown(LiveNowNext now, LiveSlot slot)
    {
        var firstIndex = now.Current?.Index ?? now.Next.FirstOrDefault()?.Index ?? 0;
        return firstIndex > 0 || (now.Current is null && now.Next.Count > 0 && now.Next[0].Id == slot.Id);
    }

    /// <summary>The start of a slot as the stage shows it: "19:30", or "??:??" while it is only a guess.</summary>
    public static string StartText(LiveNowNext now, LiveSlot slot) => StartKnown(now, slot) ? StartLabel(slot.PlannedStart) : "??:??";

    /// <summary>Local start time of a slot, as "19:30".</summary>
    public static string StartLabel(DateTimeOffset plannedStart) =>
        plannedStart.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// The last <see cref="MoveTailRows"/> full moves, oldest first so that the newest is the last row, White and Black side by side.
    /// Black is null while it is still to move.
    /// Sides come from the ply (ply 1 is White's first move), because the server writes colours in lower case.
    /// </summary>
    public static IReadOnlyList<MoveRow> MoveTail(IReadOnlyList<MoveDto> moves) =>
        moves
            .GroupBy(move => (move.Ply + 1) / 2)
            .OrderBy(group => group.Key)
            .TakeLast(MoveTailRows)
            .Select(group => new MoveRow(
                group.Key,
                group.FirstOrDefault(move => move.Ply % 2 == 1)?.San,
                group.FirstOrDefault(move => move.Ply % 2 == 0)?.San))
            .ToList();

    /// <summary>
    /// The colour of a model. Models take their slot from their place in the alphabetical list of all models, so a
    /// model keeps its colour on every game. A model not in the list gets a slot from its characters, which is also stable.
    /// </summary>
    public static string Colour(string modelId, IReadOnlyList<string> sortedModelIds, bool light)
    {
        var index = sortedModelIds.ToList().IndexOf(modelId);
        var slot = index >= 0 ? index : modelId.Sum(c => (int)c);
        var palette = light ? LightSeries : DarkSeries;
        return palette[slot % palette.Length];
    }
}

/// <summary>One line of the move tail: the move number and each side's move.</summary>
public sealed record MoveRow(int Number, string? White, string? Black);
