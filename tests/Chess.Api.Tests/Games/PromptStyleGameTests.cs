using Chess.Api.Games;
using Chess.Engine;
using Chess.Llm;
using Xunit;

namespace Chess.Api.Tests.Games;

public class PromptStyleGameTests
{
    [Fact]
    public async Task AThinkGameAgainstABoardGameFinishesAndItsAttemptsHoldTheirStyleText()
    {
        await using var harness = new GameHarness(GameHarness.RealPlayers(new FakeLlmGateway(seed: 9)));
        await harness.StartAsync();
        var gameId = await harness.SeedGameAsync(new("llm", "fake-a~think"), new("llm", "fake-b~board"));

        var events = await harness.PlayToEndAsync(gameId);

        Assert.IsType<GameFinished>(events[^1]);
        var attempts = await harness.LoadAttemptsAsync(gameId);
        Assert.NotEmpty(attempts);
        // White plays think (odd plies) and Black plays board (even plies).
        foreach (var attempt in attempts.Where(a => a.Ply % 2 == 1))
        {
            Assert.Contains("Answer with a short analysis", attempt.Prompt);
            Assert.Contains("\nMove: ", attempt.RawReply!);
        }

        foreach (var attempt in attempts.Where(a => a.Ply % 2 == 0))
        {
            Assert.Contains("Answer with one move in SAN only.", attempt.Prompt);
            Assert.DoesNotContain("Move:", attempt.RawReply!);
        }
    }

    [Fact]
    public async Task AStrategyGameFinishesAndEveryLaterPromptCarriesTheNotesAndTheOpponentsMove()
    {
        await using var harness = new GameHarness(GameHarness.RealPlayers(new FakeLlmGateway(seed: 9)));
        await harness.StartAsync();
        var gameId = await harness.SeedGameAsync(new("llm", "fake-a~strategy"), new("llm", "fake-b"));

        var events = await harness.PlayToEndAsync(gameId);

        Assert.IsType<GameFinished>(events[^1]);
        var white = (await harness.LoadAttemptsAsync(gameId)).Where(a => a.Ply % 2 == 1 && a.Number == 1).OrderBy(a => a.Ply).ToList();
        Assert.True(white.Count > 1);
        Assert.DoesNotContain("Your notes from move", white[0].Prompt);
        Assert.All(white, attempt => Assert.Contains("\nStrategy: ", attempt.RawReply!));
        Assert.All(white.Skip(1), attempt =>
        {
            Assert.Contains("\nYour notes from move ", attempt.Prompt);
            Assert.Contains("\nYour opponent's last move: ", attempt.Prompt);
        });
    }

    [Fact]
    public async Task ADeepStrategyGameFinishesWithStructuredDecisionsOnEveryMove()
    {
        await using var harness = new GameHarness(GameHarness.RealPlayers(new FakeLlmGateway(seed: 12)));
        await harness.StartAsync();
        var gameId = await harness.SeedGameAsync(new("llm", "fake-a~deep-strategy"), new("llm", "fake-b"));

        var events = await harness.PlayToEndAsync(gameId);

        Assert.IsType<GameFinished>(events[^1]);
        var white = (await harness.LoadAttemptsAsync(gameId)).Where(a => a.Ply % 2 == 1 && a.Number == 1)
            .OrderBy(a => a.Ply).ToList();
        Assert.True(white.Count > 1);
        Assert.All(white, attempt =>
        {
            Assert.Contains("\nCandidates: ", attempt.RawReply!);
            Assert.Contains("\nTrigger: ", attempt.RawReply!);
        });
        Assert.All(white.Skip(1), attempt => Assert.Contains("Your deep-strategy notes from move", attempt.Prompt));
    }
}
