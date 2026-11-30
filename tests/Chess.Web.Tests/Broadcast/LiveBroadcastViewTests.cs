using Chess.Web.Api;
using Chess.Web.Components.Pages.Broadcast;
using Xunit;

namespace Chess.Web.Tests.Broadcast;

public class LiveBroadcastViewTests
{
    [Fact]
    public void TheMoveTailKeepsTheLastSixMovesOldestFirstSoTheNewestIsLastAndLeavesBlackEmptyWhileBlackIsToMove()
    {
        var moves = Enumerable.Range(1, 15)
            // The server writes colours in lower case; the tail must not depend on them.
            .Select(ply => new MoveDto(ply, ply % 2 == 1 ? "white" : "black", $"M{ply}", "fen", 1, 0, null, null, null, null))
            .ToList();

        var tail = LiveBroadcastView.MoveTail(moves);

        Assert.Equal(6, tail.Count);
        Assert.Equal(3, tail[0].Number);
        Assert.Equal(new MoveRow(7, "M13", "M14"), tail[^2]);
        Assert.Equal(new MoveRow(8, "M15", null), tail[^1]);
    }

    [Fact]
    public void AModelKeepsItsColourAndTheLightAndDarkPalettesDiffer()
    {
        var sorted = new[] { "claude", "gemini", "gpt" };

        Assert.Equal(LiveBroadcastView.DarkSeries[1], LiveBroadcastView.Colour("gemini", sorted, light: false));
        Assert.Equal(LiveBroadcastView.Colour("gpt", sorted, light: false), LiveBroadcastView.Colour("gpt", sorted, light: false));
        Assert.NotEqual(LiveBroadcastView.Colour("gpt", sorted, light: false), LiveBroadcastView.Colour("gpt", sorted, light: true));
    }

    [Theory]
    [InlineData(0, "a moment")]
    [InlineData(-30, "a moment")]
    [InlineData(1, "00:01")]
    [InlineData(59, "00:59")]
    [InlineData(61, "01:01")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(7205, "2:00:05")]
    public void TheCountdownIsMinutesAndSecondsAndHoursFromAnHourOn(int seconds, string expected)
    {
        Assert.Equal(expected, LiveBroadcastView.CountdownText(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void ACountdownWithAFractionOfASecondRoundsUpSoItNeverReadsZeroBeforeTheStart()
    {
        Assert.Equal("00:01", LiveBroadcastView.CountdownText(TimeSpan.FromMilliseconds(100)));
        Assert.Equal("00:02", LiveBroadcastView.CountdownText(TimeSpan.FromMilliseconds(1100)));
    }

    [Fact]
    public void AStartTimeIsShownAsHoursAndMinutes()
    {
        var label = LiveBroadcastView.StartLabel(new DateTimeOffset(2026, 10, 24, 19, 30, 0, TimeSpan.Zero));

        Assert.Matches(@"^\d{2}:\d{2}$", label);
    }

    [Theory]
    [InlineData("Claude Sonnet 5.5 (Anthropic API)", "Claude Sonnet 5.5")]
    [InlineData("Claude Sonnet 5.5", "Claude Sonnet 5.5")]
    [InlineData("GPT 6 (preview)", "GPT 6 (preview)")]
    public void TheStageNamesTheModelWithoutTheProviderMark(string displayName, string expected) =>
        Assert.Equal(expected, LiveBroadcastView.WithoutProvider(displayName));

    private static LiveSlot NewSlot(int index) => new(Guid.NewGuid(), index, new PlayerSpec("llm", "a"), new PlayerSpec("llm", "b"),
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "pending", null);

    [Fact]
    public void WhileTheFirstGamePlaysNoStartTimeIsKnownAndTheStageShowsQuestionMarks()
    {
        var first = NewSlot(0);
        var next = new[] { NewSlot(1), NewSlot(2) };
        var now = new LiveNowNext("running", first, next, null, null);

        Assert.All(next, slot => Assert.Equal("??:??", LiveBroadcastView.StartText(now, slot)));
    }

    [Fact]
    public void AfterAGameHasFinishedTheStartTimesAreShown()
    {
        var now = new LiveNowNext("running", NewSlot(1), [NewSlot(2)], null, null);

        Assert.Matches(@"^\d{2}:\d{2}$", LiveBroadcastView.StartText(now, now.Next[0]));
        var between = new LiveNowNext("running", null, [NewSlot(3), NewSlot(4)], null, null);
        Assert.Matches(@"^\d{2}:\d{2}$", LiveBroadcastView.StartText(between, between.Next[1]));
    }

    [Fact]
    public void WhenTheFirstGameIsAboutToStartOnlyItsOwnTimeIsKnown()
    {
        var now = new LiveNowNext("running", null, [NewSlot(0), NewSlot(1)], null, null);

        Assert.Matches(@"^\d{2}:\d{2}$", LiveBroadcastView.StartText(now, now.Next[0]));
        Assert.Equal("??:??", LiveBroadcastView.StartText(now, now.Next[1]));
    }

    [Theory]
    [InlineData("GPT", "medium", "Think, then move", "GPT · medium · Think, then move")]
    [InlineData("GPT", null, "Classic", "GPT · Classic")]
    [InlineData("GPT", "high", null, "GPT · high")]
    [InlineData("GPT", "", "", "GPT")]
    public void ASideIsNamedWithItsEffortAndItsMode(string model, string? effort, string? style, string expected) =>
        Assert.Equal(expected, LiveBroadcastView.SideName(model, effort, style));
}
