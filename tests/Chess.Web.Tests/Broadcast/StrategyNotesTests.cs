using Chess.Web.Components.Pages.Broadcast;
using Xunit;

namespace Chess.Web.Tests.Broadcast;

/// <summary>The reading of the four note lines of a strategy player's reply, for the stage.</summary>
public class StrategyNotesTests
{
    [Fact]
    public void TheFourLinesOfAReplyAreRead()
    {
        var notes = StrategyNotes.Parse("""
            The centre is open.
            Strategy: Win the centre, then the king side.
            Plan: Nf3, d4, Bd3
            Expect: ...d5
            Watch: the pin on f3
            Move: e4
            """);

        Assert.Equal(new StrategyNotes("Win the centre, then the king side.", "Nf3, d4, Bd3", "...d5", "the pin on f3"), notes);
    }

    [Fact]
    public void MarkdownAroundTheLabelsAndTheLastOfTwoLinesAreHandled()
    {
        var notes = StrategyNotes.Parse("- **Strategy:** old aim\n1. **Strategy:** **new aim**\n> _Plan:_ Rd1\n");

        Assert.Equal("new aim", notes!.Strategy);
        Assert.Equal("Rd1", notes.Plan);
        Assert.Null(notes.Expect);
        Assert.Null(notes.Watch);
    }

    [Fact]
    public void ALineIsKeptAtTheLimitOfThePromptStyle()
    {
        var notes = StrategyNotes.Parse("Plan: " + new string('x', 400));

        Assert.Equal(StrategyNotes.FieldLimit, notes!.Plan!.Length);
    }

    [Fact]
    public void TheDeepStrategyFieldsAreReadAndCandidatesHaveTheirOwnLimit()
    {
        var notes = StrategyNotes.Parse(
            "Candidates: " + new string('x', 700) + "\nTrigger: centre closed\nMove: e4");

        Assert.Equal(StrategyNotes.CandidatesLimit, notes!.Candidates!.Length);
        Assert.Equal("centre closed", notes.Trigger);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Nf3")]
    [InlineData("Move: Nf3")]
    [InlineData("Plan:")]
    public void AReplyWithNoNoteLineHasNoNotes(string? reply) => Assert.Null(StrategyNotes.Parse(reply));
}
