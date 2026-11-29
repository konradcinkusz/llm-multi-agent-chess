using Bunit;
using Xunit;
using static Chess.Web.Tests.Broadcast.LivePageHarness;

namespace Chess.Web.Tests.Broadcast;

/// <summary>
/// The requester line and the between-games view of the OBS page (docs/BROADCAST.md section 8), against canned API
/// answers. Between games the last finished game stays on the board with its result; no replay plays. The leaderboard and request panels the owner removed in 0d1056b are not tested because they are not drawn.
/// </summary>
public class LiveReplayTests
{
    private static readonly string Current = LiveFixtures.Slot(16, "gpt", "claude", "running", LiveBroadcastServer.GameId);
    private static readonly string Pending = $"[{LiveFixtures.Slot(17, "claude", "gemini", "pending", start: "2026-10-24T19:00:00Z")}]";

    [Fact]
    public void TheStatusNamesTheRequesterWhenTheGameOnAirIsARequest()
    {
        var queue = LiveFixtures.Queue(
            playing: LiveFixtures.Request("Ana", "gpt", "claude", "playing", gameId: LiveBroadcastServer.GameId));
        var server = new LiveBroadcastServer
        {
            Now = LiveFixtures.Now("running", Current, "[]", "null"),
            Queue = queue,
            GameDetail = LiveFixtures.Detail("running", "*", null, ("white", "e4", AfterE4)),
        };
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.StartsWith("Requested by Ana · ", cut.Find("[data-testid=broadcast-status]").TextContent));
    }

    [Fact]
    public void AQueueThatFailsIsNotAnErrorOnTheStream()
    {
        var server = new LiveBroadcastServer { Now = LiveFixtures.Now("running", Current, "[]", "null"), QueueFails = true };
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.True(server.StreamOpen));
        Assert.Empty(cut.FindAll("[data-testid=broadcast-link]"));
        Assert.DoesNotContain("HTTP", cut.Markup);
    }

    [Fact]
    public void BetweenGamesTheLastGameStaysOnTheBoardWithItsResultAndTheCountdownShows()
    {
        var server = BetweenGames(next: Pending);
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.Contains("won (1-0)", cut.Find("[data-testid=broadcast-last]").TextContent));
        Assert.StartsWith("Last game: ", cut.Find("[data-testid=broadcast-status]").TextContent);
        Assert.Equal(new[] { "e5", "e7" }, Highlighted(cut));
        Assert.Single(cut.FindAll("[data-testid=broadcast-intermission]"));
        Assert.Single(cut.FindAll("[data-testid=broadcast-countdown]"));
    }

    [Fact]
    public void WithNoFurtherGameTheLastGameStaysAndThereIsNoCountdown()
    {
        var server = BetweenGames(next: "[]");
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=broadcast-last]")));
        Assert.Empty(cut.FindAll("[data-testid=broadcast-countdown]"));
    }

    [Fact]
    public void AGameGoingOnAirTakesTheLastGameOffTheBoard()
    {
        var server = BetweenGames(next: Pending);
        using var ctx = new BunitContext();
        Wire(ctx, server);
        var cut = Render(ctx);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=broadcast-last]")));

        server.Now = LiveFixtures.Now("running", Current, "[]", "null");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=broadcast-last]")));
        Assert.Empty(cut.FindAll("[data-testid=broadcast-intermission]"));
    }

    [Fact]
    public void WithoutAStoredGameTheIntermissionShowsTheNextGameOnly()
    {
        var server = BetweenGames(next: Pending);
        server.Games = null;
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=broadcast-countdown]")));
        Assert.Empty(cut.FindAll("[data-testid=broadcast-last]"));
        Assert.Empty(cut.FindAll("[data-testid=broadcast-link]"));
    }

    [Fact]
    public void WhilePausedTheCardSaysPaused()
    {
        var server = BetweenGames(next: "[]");
        server.Now = LiveFixtures.Now("paused", "null", "[]", "null");
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.Contains("Paused", cut.Find("[data-testid=broadcast-intermission]").TextContent));
    }

    private static LiveBroadcastServer BetweenGames(string next) => new()
    {
        Now = LiveFixtures.Now("running", "null", next, "null"),
        Queue = LiveFixtures.Queue(),
        Games = LiveFixtures.Page(LiveFixtures.Summary("finished", "1-0", "checkmate", 2)),
        GameDetail = LiveFixtures.Detail("finished", "1-0", "checkmate", ("white", "e4", AfterE4), ("black", "e5", AfterE5)),
    };
}
