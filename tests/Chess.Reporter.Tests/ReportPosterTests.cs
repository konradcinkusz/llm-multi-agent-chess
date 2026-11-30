using Chess.Reporter;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Chess.Reporter.Tests;

public class ReportPosterTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Game1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Game2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task WithoutAnIssueNothingIsReadOrPosted()
    {
        var world = new World { IssueNumber = null };

        var posted = await world.Poster().RunOnceAsync(CancellationToken.None);

        Assert.Equal(0, posted);
        Assert.Equal(0, world.Api.Calls);
        Assert.Empty(world.Issue.Posted);
    }

    [Fact]
    public async Task AGameThatFinishedAfterTheStartIsPostedOnceWithItsMarker()
    {
        var world = new World();
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "REPORT 1");
        var poster = world.Poster();

        Assert.Equal(1, await poster.RunOnceAsync(CancellationToken.None));
        Assert.Equal(0, await poster.RunOnceAsync(CancellationToken.None));

        var body = Assert.Single(world.Issue.Posted);
        Assert.StartsWith(ReportMarker.For(Game1) + "\n", body);
        Assert.Contains("REPORT 1", body);
        Assert.Equal(1, world.Api.ReportRequests[Game1]);
    }

    [Fact]
    public async Task AGameTheIssueAlreadyReportsIsNotPostedAgain()
    {
        var world = new World();
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "REPORT 1");
        world.Issue.Reported.Add(Game1);

        Assert.Equal(0, await world.Poster().RunOnceAsync(CancellationToken.None));

        Assert.Empty(world.Issue.Posted);
        Assert.False(world.Api.ReportRequests.ContainsKey(Game1)); // the model is not asked either
    }

    [Fact]
    public async Task AGamePlayedBeforeTheReporterStartedIsLeftOut()
    {
        var world = new World();
        world.Api.Add(Game1, Finished(Start.AddMinutes(-30)), "OLD");

        Assert.Equal(0, await world.Poster().RunOnceAsync(CancellationToken.None));

        Assert.Empty(world.Issue.Posted);
    }

    [Fact]
    public async Task SinceBringsBackTheGamesAlreadyPlayed()
    {
        var world = new World { Since = Start.AddHours(-1) };
        world.Api.Add(Game1, Finished(Start.AddMinutes(-30)), "EARLIER");

        Assert.Equal(1, await world.Poster().RunOnceAsync(CancellationToken.None));

        Assert.Contains("EARLIER", Assert.Single(world.Issue.Posted));
    }

    [Theory]
    [InlineData("*", null)]
    [InlineData("1-0", "interrupted")]
    public async Task AnUndecidedOrInterruptedGameIsNotReported(string result, string? termination)
    {
        var world = new World();
        world.Api.Add(Game1, new GameInfo("finished", result, termination, Start.AddMinutes(5)), "NO");

        Assert.Equal(0, await world.Poster().RunOnceAsync(CancellationToken.None));

        Assert.Empty(world.Issue.Posted);
        Assert.False(world.Api.ReportRequests.ContainsKey(Game1));
    }

    [Fact]
    public async Task AGameThatIsStillRunningIsLookedAtAgainLater()
    {
        var world = new World();
        world.Api.Add(Game1, new GameInfo("running", "*", null, null), "LATER");
        var poster = world.Poster();

        Assert.Equal(0, await poster.RunOnceAsync(CancellationToken.None));
        world.Api.Games[Game1] = Finished(Start.AddMinutes(5));

        Assert.Equal(1, await poster.RunOnceAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AReportThatIsNotReadyYetIsAskedForAgainAtTheNextLook()
    {
        var world = new World();
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "READY LATER");
        world.Api.NotReady.Add(Game1);
        var poster = world.Poster();

        Assert.Equal(0, await poster.RunOnceAsync(CancellationToken.None));
        Assert.Empty(world.Issue.Posted);

        world.Api.NotReady.Clear();
        Assert.Equal(1, await poster.RunOnceAsync(CancellationToken.None));
        Assert.Contains("READY LATER", Assert.Single(world.Issue.Posted));
    }

    [Fact]
    public async Task TheGamesAreReportedOldestFirst()
    {
        var world = new World();
        world.Api.Add(Game2, Finished(Start.AddMinutes(20)), "SECOND");
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "FIRST");

        Assert.Equal(2, await world.Poster().RunOnceAsync(CancellationToken.None));

        Assert.Contains("FIRST", world.Issue.Posted[0]);
        Assert.Contains("SECOND", world.Issue.Posted[1]);
    }

    [Fact]
    public async Task ADryRunPostsNothingAndDoesNotRepeat()
    {
        var world = new World { DryRun = true };
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "DRY");
        var poster = world.Poster();

        Assert.Equal(1, await poster.RunOnceAsync(CancellationToken.None));
        Assert.Equal(0, await poster.RunOnceAsync(CancellationToken.None));

        Assert.Empty(world.Issue.Posted);
        Assert.Equal(1, world.Api.ReportRequests[Game1]);
    }

    [Fact]
    public async Task APostThatFailsIsTriedAgainAndThenGivenUp()
    {
        var world = new World { MaxAttempts = 3 };
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "FAILS");
        world.Issue.FailPosts = true;
        var poster = world.Poster();

        for (var i = 0; i < 6; i++)
        {
            await poster.RunOnceAsync(CancellationToken.None);
        }

        Assert.Equal(3, world.Issue.PostAttempts);
    }

    [Fact]
    public async Task AReportThatCannotBeFetchedIsTriedAgainAndThenGivenUp()
    {
        var world = new World { MaxAttempts = 2 };
        world.Api.Add(Game1, Finished(Start.AddMinutes(5)), "X");
        world.Api.FailReports = true;
        var poster = world.Poster();

        for (var i = 0; i < 5; i++)
        {
            await poster.RunOnceAsync(CancellationToken.None);
        }

        Assert.Equal(2, world.Api.ReportRequests[Game1]);
        Assert.Empty(world.Issue.Posted);
    }

    [Fact]
    public void TheMarkerRoundTripsAndIgnoresOtherText()
    {
        var text = $"hello\n{ReportMarker.For(Game1)}\n### body\n<!-- something else -->\n{ReportMarker.For(Game2)}";

        var games = ReportMarker.Parse(text);

        Assert.Equal(new HashSet<Guid> { Game1, Game2 }, games);
        Assert.Empty(ReportMarker.Parse("no marker here"));
    }

    private static GameInfo Finished(DateTimeOffset at) => new("finished", "1-0", "checkmate", at);

    private sealed class World
    {
        public int? IssueNumber { get; set; } = 144;
        public DateTimeOffset? Since { get; set; }
        public bool DryRun { get; set; }
        public int MaxAttempts { get; set; } = 5;
        public FakeApi Api { get; } = new();
        public FakeIssue Issue { get; } = new();

        public ReportPoster Poster() => new(Api, Issue,
            Options.Create(new ReporterOptions { Issue = IssueNumber, Since = Since, DryRun = DryRun, MaxAttempts = MaxAttempts }),
            new FixedClock(Start), NullLogger<ReportPoster>.Instance);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
