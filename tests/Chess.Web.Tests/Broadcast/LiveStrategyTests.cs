using Bunit;
using Xunit;
using static Chess.Web.Tests.Broadcast.LivePageHarness;

namespace Chess.Web.Tests.Broadcast;

/// <summary>The mode next to the effort of a side, and the notes of a strategy player, on the OBS page.</summary>
public class LiveStrategyTests
{
    private static readonly string Current = LiveFixtures.Slot(16, "gpt", "claude", "running", LiveBroadcastServer.GameId);

    private const string FirstReply = "Strategy: Control the centre.\nPlan: e4, Nf3, d4\nExpect: ...e5\nWatch: the long diagonal\nMove: e4";

    private static LiveBroadcastServer Server(string white, string black, string? attempts = null) => new()
    {
        Now = LiveFixtures.Now("running", Current, "[]", "null"),
        GameDetail = LiveFixtures.Detail("running", "*", null, ("white", "e4", AfterE4))
            .Replace("\"modelId\":\"gpt\"", $"\"modelId\":\"{white}\"").Replace("\"modelId\":\"claude\"", $"\"modelId\":\"{black}\""),
        Attempts = attempts,
    };

    private static string[] Requests(LiveBroadcastServer server) =>
        server.Handler.Requests.ToArray().Select(request => request.Target).ToArray();

    [Fact]
    public void ASideIsNamedWithItsEffortAndItsMode()
    {
        var server = Server("gpt@medium~think", "claude");
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx, query: "?notes=true");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("GPT · medium · Think, then move", cut.Find("[data-testid=broadcast-white]").TextContent.Trim());
            Assert.Equal("Claude · Classic", cut.Find("[data-testid=broadcast-black]").TextContent.Trim());
        });
    }

    [Fact]
    public void AStrategyPlayerShowsItsNotesAndTheOtherSideShowsNone()
    {
        var server = Server("gpt@medium~strategy", "claude~think", LiveFixtures.AttemptPage(LiveFixtures.Attempt(1, "gpt@medium~strategy", FirstReply)));
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx, query: "?notes=true");

        cut.WaitForAssertion(() => Assert.Equal("Control the centre.", cut.Find("[data-testid=broadcast-notes-white] [data-testid=notes-strategy]").TextContent));
        Assert.Equal("e4, Nf3, d4", cut.Find("[data-testid=notes-plan]").TextContent);
        Assert.Equal("...e5", cut.Find("[data-testid=notes-expect]").TextContent);
        Assert.Equal("the long diagonal", cut.Find("[data-testid=notes-watch]").TextContent);
        Assert.Contains("White notes", cut.Find("[data-testid=broadcast-notes-white] h2").TextContent);
        Assert.Contains("Strategy notes", cut.Find("[data-testid=broadcast-notes-white] h2").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=broadcast-notes-black]"));
    }

    [Fact]
    public void ADeepStrategyPlayerShowsCandidatesAndItsReplanTrigger()
    {
        const string reply =
            "Strategy: Control the centre.\nCandidates: e4: expect e5; d4: expect d5; Nf3: expect d5\n" +
            "Plan: e4, Nf3\nExpect: e5\nWatch: a tactical fork\nTrigger: the centre closes\nMove: e4";
        var server = Server("gpt~deep-strategy", "claude", LiveFixtures.AttemptPage(
            LiveFixtures.Attempt(1, "gpt~deep-strategy", reply)));
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx, query: "?notes=true");

        cut.WaitForAssertion(() => Assert.Equal(
            "e4: expect e5; d4: expect d5; Nf3: expect d5",
            cut.Find("[data-testid=broadcast-notes-white] [data-testid=notes-candidates]").TextContent));
        Assert.Equal("the centre closes", cut.Find("[data-testid=notes-trigger]").TextContent);
        Assert.Contains("Deep strategy", cut.Find("[data-testid=broadcast-notes-white] h2").TextContent);
    }

    [Fact]
    public void TheNotesFollowEachMoveOfTheGame()
    {
        var server = Server("gpt~strategy", "claude", LiveFixtures.AttemptPage(LiveFixtures.Attempt(1, "gpt~strategy", FirstReply)));
        using var ctx = new BunitContext();
        Wire(ctx, server);
        var cut = Render(ctx, query: "?notes=true");
        cut.WaitForAssertion(() => Assert.Equal("e4, Nf3, d4", cut.Find("[data-testid=notes-plan]").TextContent));
        cut.WaitForAssertion(() => Assert.True(server.StreamOpen));

        server.Attempts = LiveFixtures.AttemptPage(
            LiveFixtures.Attempt(3, "gpt~strategy", "Strategy: Open the f-file.\nPlan: Rf1\nExpect: ...d6\nWatch: the back rank\nMove: Nf3"),
            LiveFixtures.Attempt(2, "claude", "Move: e5"),
            LiveFixtures.Attempt(1, "gpt~strategy", FirstReply));
        _ = server.SendAsync("MovePlayed", LiveFixtures.MovePlayed(2, "Black", "e5", AfterE5));

        cut.WaitForAssertion(() => Assert.Equal("Rf1", cut.Find("[data-testid=notes-plan]").TextContent));
        Assert.Equal("Open the f-file.", cut.Find("[data-testid=notes-strategy]").TextContent);
        server.EndStream();
    }

    [Fact]
    public void WhoseNotesAreReadIsDecidedByThePlyNotByTheModelName()
    {
        // Both sides are the same model and style: only the ply says whose reply it is. The black reply (ply 2) is not white's.
        var server = Server("gpt~strategy", "gpt~strategy", LiveFixtures.AttemptPage(
            LiveFixtures.Attempt(2, "gpt~strategy", "Strategy: Black aim\nPlan: ...c5"),
            LiveFixtures.Attempt(1, "gpt~strategy", "Strategy: White aim\nPlan: d4")));
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx, query: "?notes=true");

        cut.WaitForAssertion(() => Assert.Equal("White aim", cut.Find("[data-testid=broadcast-notes-white] [data-testid=notes-strategy]").TextContent));
        Assert.Equal("Black aim", cut.Find("[data-testid=broadcast-notes-black] [data-testid=notes-strategy]").TextContent);
    }

    [Fact]
    public void ANoteLessGameAsksForNoAttemptsAndShowsNoPanel()
    {
        var server = Server("gpt~think", "claude");
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx, query: "?notes=true");

        cut.WaitForAssertion(() => Assert.Equal("GPT · Think, then move", cut.Find("[data-testid=broadcast-white]").TextContent.Trim()));
        Assert.Empty(cut.FindAll("[data-testid^=broadcast-notes-]"));
        Assert.DoesNotContain(Requests(server), target => target.StartsWith("/api/attempts", StringComparison.Ordinal));
    }

    [Fact]
    public void TheNotesAreNotShownNorReadUnlessAskedFor()
    {
        var server = Server("gpt~strategy", "claude~strategy", LiveFixtures.AttemptPage(LiveFixtures.Attempt(1, "gpt~strategy", FirstReply)));
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx);

        cut.WaitForAssertion(() => Assert.Equal("GPT · Strategy notes", cut.Find("[data-testid=broadcast-white]").TextContent.Trim()));
        cut.WaitForAssertion(() => Assert.True(server.StreamOpen));
        Assert.Empty(cut.FindAll("[data-testid^=broadcast-notes-]"));
        Assert.DoesNotContain(Requests(server), target => target.StartsWith("/api/attempts", StringComparison.Ordinal));
    }

    [Fact]
    public void AFailingAttemptsReadKeepsTheStageUpAndSaysThereAreNoNotesYet()
    {
        var server = Server("gpt~strategy", "claude");
        server.AttemptsFail = true;
        using var ctx = new BunitContext();
        Wire(ctx, server);

        var cut = Render(ctx, query: "?notes=true");

        cut.WaitForAssertion(() => Assert.Contains("GPT", cut.Find("[data-testid=broadcast-white]").TextContent));
        cut.WaitForAssertion(() => Assert.Equal("No notes yet.", cut.Find("[data-testid=broadcast-notes-white] p").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=broadcast-link]"));
        cut.WaitForAssertion(() => Assert.True(server.StreamOpen));
    }
}
