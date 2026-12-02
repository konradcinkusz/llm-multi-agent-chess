using Xunit;
using Chess.Api.Broadcast;

namespace Chess.Api.Tests.Broadcast;

/// <summary>The pause between games is the game gap, eaten by lateness against the re-timed start of the next slot.</summary>
public sealed class BroadcastRunnerGapTests
{
    private static readonly DateTimeOffset Ended = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(7);

    [Fact]
    public void AGameThatEndsEarlyKeepsTheWholeGap()
    {
        // The next slot was planned 30 minutes away: the game ended well before it.
        Assert.Equal(Gap, BroadcastRunner.GapAfter(Ended, Ended.AddMinutes(30), Gap));
    }

    [Fact]
    public void AGameThatEndsExactlyOneGapBeforeTheNextStartKeepsTheWholeGap()
    {
        Assert.Equal(Gap, BroadcastRunner.GapAfter(Ended, Ended + Gap, Gap));
    }

    [Fact]
    public void ALateGameWaitsOnlyForWhatIsLeftOfTheGap()
    {
        // Three minutes late against the planned gap: four of the seven minutes are left.
        Assert.Equal(TimeSpan.FromMinutes(4), BroadcastRunner.GapAfter(Ended, Ended.AddMinutes(4), Gap));
    }

    [Fact]
    public void AGameThatEndsAtTheNextPlannedStartIsFollowedAtOnce()
    {
        Assert.Equal(TimeSpan.Zero, BroadcastRunner.GapAfter(Ended, Ended, Gap));
    }

    [Fact]
    public void AGameThatRanPastTheNextPlannedStartIsFollowedAtOnce()
    {
        Assert.Equal(TimeSpan.Zero, BroadcastRunner.GapAfter(Ended, Ended.AddMinutes(-20), Gap));
    }

    [Fact]
    public void WithNoPendingSlotTheGapIsKept()
    {
        Assert.Equal(Gap, BroadcastRunner.GapAfter(Ended, null, Gap));
    }

    [Fact]
    public void AZeroGapStaysZero()
    {
        Assert.Equal(TimeSpan.Zero, BroadcastRunner.GapAfter(Ended, Ended.AddMinutes(5), TimeSpan.Zero));
    }
}
