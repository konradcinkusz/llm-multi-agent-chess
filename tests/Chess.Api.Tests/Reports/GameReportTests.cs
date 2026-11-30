using System.Net;
using System.Net.Http.Json;
using Chess.Analysis;
using Chess.Api.Contracts;
using Chess.Api.Persistence;
using Chess.Api.Persistence.Entities;
using Chess.Api.Reports;
using Chess.Api.Tests.Usage;
using Chess.Llm;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Chess.Api.Tests.Reports;

public class GameReportTests
{
    private static readonly PlayerSpec FakeA = new("llm", "fake-a");
    private static readonly PlayerSpec FakeB = new("llm", "fake-b");

    [Fact]
    public void TheFiguresAreCountedPerSideAndThresholdsAreTheDocumentedOnes()
    {
        var game = Game();
        var moves = new[]
        {
            Move(1, "white", "e4", 0), Move(2, "black", "e5", 49), Move(3, "white", "Qh5", 50), Move(4, "black", "Nc6", 99),
            Move(5, "white", "Qxf7", 100), Move(6, "black", "Nf6", 299), Move(7, "white", "Kd1", 300), Move(8, "black", "d5", null),
        };

        var facts = GameReportFacts.From(game, moves, [], usage: null, worstMoves: 3);

        Assert.True(facts.EngineScored);
        Assert.Equal((4, 4, 1, 1, 1, 1), (facts.White.Moves, facts.White.Analysed, facts.White.Best,
            facts.White.Inaccuracies, facts.White.Mistakes, facts.White.Blunders));
        Assert.Equal((4, 3, 0, 1, 1, 0), (facts.Black.Moves, facts.Black.Analysed, facts.Black.Best,
            facts.Black.Inaccuracies, facts.Black.Mistakes, facts.Black.Blunders));
        Assert.Equal(112.5, facts.White.AverageCpl);
        Assert.Equal(149, facts.Black.AverageCpl!.Value, 6);
        Assert.Equal([7, 6, 5], facts.Worst.Select(m => m.Ply)); // costliest first, at most the three asked for
    }

    [Fact]
    public void RejectedAttemptsAndTimeoutsAreCounted()
    {
        var facts = GameReportFacts.From(Game(), [Move(1, "white", "e4", null)],
            [new RejectedAttempt(1, "timeout"), new RejectedAttempt(1, "illegal"), new RejectedAttempt(3, "timeout")], null, 5);

        Assert.Equal(3, facts.Rejected);
        Assert.Equal(2, facts.Timeouts);
    }

    [Fact]
    public void TheMarkdownCarriesTheTableTheCostliestMovesAndTheCommentary()
    {
        var facts = GameReportFacts.From(Game(), [Move(1, "white", "e4", 0), Move(2, "black", "g5", 574, best: "Nf6")], [], null, 5);

        var markdown = GameReportBuilder.Markdown(facts, "White was simply better.", "Commentary by `fake-a`.");

        Assert.Contains("### fake-a vs fake-b: White wins", markdown);
        Assert.Contains("Result `1-0` (checkmate) after 1 move (2 plies).", markdown);
        Assert.Contains("| Average centipawn loss | 0 | 574 |", markdown);
        Assert.Contains("| Blunders (300+ cp) | 0 | 1 |", markdown);
        Assert.Contains("**Commentary**\n\nWhite was simply better.", markdown);
        Assert.Contains("| 1... g5 (black) | `g5` | `Nf6` | 574 cp |", markdown);
        Assert.Contains("Commentary by `fake-a`.", markdown);
        Assert.DoesNotContain("<script", markdown);
    }

    [Fact]
    public void WithoutEngineScoresThereAreNoCentipawnFiguresAndTheReportSaysSo()
    {
        var facts = GameReportFacts.From(Game(), [Move(1, "white", "e4", null), Move(2, "black", "e5", null)], [], null, 5);

        var markdown = GameReportBuilder.Markdown(facts, commentary: null, commentaryNote: "No commentary: no model is configured.");

        Assert.False(facts.EngineScored);
        Assert.DoesNotContain("centipawn loss |", markdown);
        Assert.DoesNotContain("**Commentary**", markdown);
        Assert.Contains("No Stockfish scores for this game", markdown);
        Assert.Contains("No commentary: no model is configured.", markdown);
        Assert.Contains("Every reply was accepted at the first try.", markdown);
    }

    [Fact]
    public void ThePrimaryFiguresAreTheSameWhateverTheCulture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
            var facts = GameReportFacts.From(Game(), [Move(1, "white", "e4", 12), Move(2, "black", "e5", 5)], [], null, 5);

            var markdown = GameReportBuilder.Markdown(facts, null, null);

            Assert.Contains("| Time per move (average / slowest) | 1.5 s / 1.5 s | 1.5 s / 1.5 s |", markdown);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(1, "1.")]
    [InlineData(2, "1...")]
    [InlineData(23, "12.")]
    [InlineData(24, "12...")]
    public void AMoveIsNamedByItsNumberNotItsPly(int ply, string label) =>
        Assert.Equal(label, GameReportBuilder.MoveLabel(ply));

    [Fact]
    public async Task AFinishedGameGetsAReportWithTheCommentaryOfTheConfiguredModel()
    {
        var commentator = new CommentatorGateway("A tidy game, decided by one blunder.");
        using var app = new UsageApp();
        using var configured = NoEngine(app, "commentator", commentator);
        using var client = configured.CreateClient();
        var gameId = await UsageEndpointTests.StartAndWaitAsync(client, FakeA, FakeB);

        var response = await client.PostAsync($"/api/games/{gameId}/report", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<GameReportDto>();
        Assert.Equal(gameId, report!.GameId);
        Assert.Equal("commentator", report.CommentaryModel);
        Assert.Contains("### fake-a vs fake-b", report.Markdown);
        Assert.Contains("**Commentary**\n\nA tidy game, decided by one blunder.", report.Markdown);
        Assert.Contains("Commentary by `commentator`", report.Markdown);
        Assert.Contains("credits", report.Markdown); // the cost of the two players, from the game's attempts

        // The model is given the figures and the moves, and told to state nothing else.
        var asked = Assert.Single(commentator.Asked);
        Assert.Contains("Use only the figures and the moves you are given", asked.System);
        Assert.Contains("White: fake-a", asked.Prompt);
        Assert.Contains("PGN:", asked.Prompt);
    }

    [Fact]
    public async Task AModelThatCannotAnswerLeavesTheReportWithoutCommentaryInsteadOfFailingIt()
    {
        // The fake gateway answers only with chess moves and throws on any other prompt, as a model that does not answer would.
        using var app = new UsageApp();
        using var configured = NoEngine(app, "fake-a");
        using var client = configured.CreateClient();
        var gameId = await UsageEndpointTests.StartAndWaitAsync(client, FakeA, FakeB);

        var response = await client.PostAsync($"/api/games/{gameId}/report", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<GameReportDto>();
        Assert.Null(report!.CommentaryModel);
        Assert.DoesNotContain("**Commentary**", report.Markdown);
        Assert.Contains("No commentary: `fake-a` did not answer", report.Markdown);
    }

    [Fact]
    public async Task WithNoModelConfiguredTheReportIsTheFiguresAlone()
    {
        using var app = new UsageApp();
        using var configured = NoEngine(app, "");
        using var client = configured.CreateClient();
        var gameId = await UsageEndpointTests.StartAndWaitAsync(client, FakeA, FakeB);

        var report = await (await client.PostAsync($"/api/games/{gameId}/report", content: null))
            .Content.ReadFromJsonAsync<GameReportDto>();

        Assert.Null(report!.CommentaryModel);
        Assert.DoesNotContain("**Commentary**", report.Markdown);
        Assert.Contains("No commentary: no model is configured", report.Markdown);
    }

    [Fact]
    public async Task AnUnknownGameIs404()
    {
        using var app = new UsageApp();
        using var client = app.CreateClient();

        var response = await client.PostAsync($"/api/games/{Guid.NewGuid()}/report", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AGameWithoutAResultHasNoReport()
    {
        using var app = new UsageApp();
        using var client = app.CreateClient();
        var id = Guid.NewGuid();
        await using (var db = await app.Services.GetRequiredService<IDbContextFactory<ArenaDbContext>>().CreateDbContextAsync())
        {
            db.Games.Add(new GameEntity { Id = id, WhiteKind = "llm", WhiteModel = "fake-a", BlackKind = "llm", BlackModel = "fake-b",
                Result = "*", Termination = "interrupted", StartFen = "x", CurrentFen = "x", FinishedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsync($"/api/games/{id}/report", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task WhileStockfishHasNotScoredTheMovesTheReportIsNotBuiltAndTheModelIsNotAsked()
    {
        using var app = new UsageApp();
        using var configured = app.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMoveQualityAnalyzer>();
            services.AddSingleton<IMoveQualityAnalyzer>(new AvailableEngine());
        }));
        using var client = configured.CreateClient();
        var id = Guid.NewGuid();
        await using (var db = await configured.Services.GetRequiredService<IDbContextFactory<ArenaDbContext>>().CreateDbContextAsync())
        {
            db.Games.Add(new GameEntity { Id = id, WhiteKind = "llm", WhiteModel = "fake-a", BlackKind = "llm", BlackModel = "fake-b",
                Result = "1-0", Termination = "checkmate", StartFen = "x", CurrentFen = "x", FinishedAt = DateTimeOffset.UtcNow });
            db.Moves.Add(new MoveEntity { GameId = id, Ply = 1, Color = "white", San = "e4", FenAfter = "x" });
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsync($"/api/games/{id}/report", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Analysis pending", await response.Content.ReadAsStringAsync());
    }

    /// <summary>The app with no engine, whatever is installed on the machine that runs the tests, and the commentary model set.</summary>
    private static WebApplicationFactory<Program> NoEngine(UsageApp app, string model, ILlmGateway? gateway = null) =>
        app.WithWebHostBuilder(b =>
        {
            b.UseSetting("Arena:Reports:Model", model);
            b.ConfigureTestServices(services =>
            {
                services.RemoveAll<IMoveQualityAnalyzer>();
                services.AddSingleton<IMoveQualityAnalyzer>(new NoOpMoveQualityAnalyzer());
                if (gateway is not null)
                {
                    services.RemoveAll<ILlmGateway>();
                    services.AddSingleton(gateway);
                }
            });
        });

    /// <summary>
    /// The priced fake plays the games; the model named <c>commentator</c> answers with a fixed text and keeps what it was asked.
    /// </summary>
    private sealed class CommentatorGateway(string reply) : ILlmGateway
    {
        private readonly PricedFakeGateway players = new(new FakeLlmGateway(seed: 5));

        public string Reply { get; } = reply;

        public List<(string System, string Prompt)> Asked { get; } = [];

        public LlmGatewayStatus Status => new(LlmGatewayState.Ready, "stub");

        public Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct) => players.ListModelsAsync(ct);

        public async Task<ILlmConversation> StartConversationAsync(LlmConversationOptions options, CancellationToken ct) =>
            options.ModelId == "commentator" ? new Conversation(this, options) : await players.StartConversationAsync(options, ct);

        private sealed class Conversation(CommentatorGateway owner, LlmConversationOptions options) : ILlmConversation
        {
            public string ModelId => options.ModelId;

            public Task<LlmReply> AskAsync(string prompt, CancellationToken ct)
            {
                owner.Asked.Add((options.SystemPrompt, prompt));
                return Task.FromResult(new LlmReply(owner.Reply, TimeSpan.Zero, 10, 10));
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class AvailableEngine : IMoveQualityAnalyzer
    {
        public bool IsAvailable => true;

        public Task<IReadOnlyList<MoveQuality>> AnalyzeAsync(string startFen, IReadOnlyList<string> sanMoves, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MoveQuality>>([]);

        public Task<int?> EvaluateAsync(string fen, CancellationToken ct) => Task.FromResult<int?>(null);
    }

    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";
    private const string AfterE5 = "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2";

    [Fact]
    public async Task TheCostliestMovesComeWithTheEnginesEvaluationAndLinesAndTheModelIsGivenThemToo()
    {
        var commentator = new CommentatorGateway("The blunder on move one decided it.");
        var positions = new FakePositions();
        var (app, gameId) = await SeededAsync(commentator, positions);
        using var _ = app;
        using var client = app.CreateClient();

        var report = await (await client.PostAsync($"/api/games/{gameId}/report", content: null))
            .Content.ReadFromJsonAsync<GameReportDto>();

        // Two searches per costly move: the position before it and the position after it, each cut to the configured plies.
        Assert.Equal([(AfterE4, 6), (AfterE5, 6)], positions.Asked);
        Assert.Contains("**What the engine saw**", report!.Markdown);
        Assert.Contains("- **1... e5** (black): White +0.30 before the move, decisive for White (mate or 10+ pawns) after it", report.Markdown);
        Assert.Contains("  - engine's line: `1... c5 2. Nf3`", report.Markdown);
        Assert.Contains("  - after the move played: `2. Nf3`", report.Markdown);

        var prompt = Assert.Single(commentator.Asked).Prompt;
        Assert.Contains("engine's line: 1... c5 2. Nf3", prompt);
        Assert.Contains("after the move played: 2. Nf3", prompt);
    }

    [Fact]
    public async Task WhenTheEngineFailsOnceTheReportGoesOutWithoutLinesAndTheEngineIsNotAskedAgain()
    {
        var positions = new FakePositions { Fail = true };
        var (app, gameId) = await SeededAsync(new CommentatorGateway("ok"), positions);
        using var _ = app;
        using var client = app.CreateClient();

        var response = await client.PostAsync($"/api/games/{gameId}/report", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<GameReportDto>();
        Assert.DoesNotContain("What the engine saw", report!.Markdown);
        Assert.Contains("**Costliest moves**", report.Markdown); // the figures stay
        Assert.Single(positions.Asked); // the first search failed; the second position and later moves were not tried
    }

    /// <summary>A finished game in the database whose second move was a blunder, with the commentator and the analyzer given.</summary>
    private static async Task<(WebApplicationFactory<Program> App, Guid GameId)> SeededAsync(CommentatorGateway gateway, FakePositions positions)
    {
        var app = new UsageApp().WithWebHostBuilder(b =>
        {
            b.UseSetting("Arena:Reports:Model", "commentator");
            b.ConfigureTestServices(services =>
            {
                services.RemoveAll<IMoveQualityAnalyzer>();
                services.AddSingleton<IMoveQualityAnalyzer>(new NoOpMoveQualityAnalyzer());
                services.RemoveAll<IPositionAnalyzer>();
                services.AddSingleton<IPositionAnalyzer>(positions);
                services.RemoveAll<ILlmGateway>();
                services.AddSingleton<ILlmGateway>(gateway);
            });
        });

        var id = Guid.NewGuid();
        await using var db = await app.Services.GetRequiredService<IDbContextFactory<ArenaDbContext>>().CreateDbContextAsync();
        db.Games.Add(new GameEntity { Id = id, WhiteKind = "llm", WhiteModel = "fake-a", BlackKind = "llm", BlackModel = "fake-b",
            Result = "1-0", Termination = "checkmate", StartFen = StartFen, CurrentFen = AfterE5, PlyCount = 2,
            FinishedAt = DateTimeOffset.UtcNow.AddHours(-1), Pgn = "1. e4 e5 1-0" });
        db.Moves.Add(new MoveEntity { GameId = id, Ply = 1, Color = "white", San = "e4", FenAfter = AfterE4, CentipawnLoss = 0, BestSan = "e4" });
        db.Moves.Add(new MoveEntity { GameId = id, Ply = 2, Color = "black", San = "e5", FenAfter = AfterE5, CentipawnLoss = 400, BestSan = "c5" });
        await db.SaveChangesAsync();
        return (app, id);
    }

    /// <summary>An engine that answers the position before the costly move with White +0.30 and a line, the one after it with a mate.</summary>
    private sealed class FakePositions : IPositionAnalyzer
    {
        public bool IsAvailable => true;

        public bool Fail { get; init; }

        public List<(string Fen, int Plies)> Asked { get; } = [];

        public Task<PositionAnalysis?> AnalyzePositionAsync(string fen, int plies, CancellationToken ct)
        {
            Asked.Add((fen, plies));
            if (Fail)
            {
                throw new TimeoutException("the search hung");
            }

            return Task.FromResult<PositionAnalysis?>(fen == AfterE4
                ? new PositionAnalysis(30, ["c5", "Nf3"])
                : new PositionAnalysis(1000, ["Nf3"]));
        }
    }

    private static GameEntity Game() => new()
    {
        Id = Guid.NewGuid(), WhiteKind = "llm", WhiteModel = "fake-a", BlackKind = "llm", BlackModel = "fake-b",
        Result = "1-0", Termination = "checkmate", StartFen = "x", CurrentFen = "x",
    };

    private static MoveEntity Move(int ply, string color, string san, int? cpl, string? best = null) => new()
    {
        Ply = ply, Color = color, San = san, CentipawnLoss = cpl, BestSan = best, LatencyMs = 1500, FenAfter = "x",
    };
}
