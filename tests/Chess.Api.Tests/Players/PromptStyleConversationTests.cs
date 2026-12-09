using Chess.Api.Players;
using Chess.Api.Players.Prompts;
using Chess.Engine;
using Chess.Llm;
using Microsoft.Extensions.Options;
using Xunit;

namespace Chess.Api.Tests.Players;

/// <summary>Counts the conversations a gateway opens, so a test can tell one per game from one per move.</summary>
internal sealed class CountingGateway(ILlmGateway inner) : ILlmGateway
{
    public int Opened { get; private set; }

    public LlmGatewayStatus Status => inner.Status;

    public Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct) => inner.ListModelsAsync(ct);

    public async Task<ILlmConversation> StartConversationAsync(LlmConversationOptions options, CancellationToken ct)
    {
        Opened++;
        return await inner.StartConversationAsync(options, ct);
    }
}

/// <summary>Opens a scripted conversation per call; each conversation takes the next queued reply and records its prompts.</summary>
internal sealed class RecordingGateway : ILlmGateway
{
    public List<ScriptedConversation> Conversations { get; } = [];

    public Queue<string> Replies { get; } = new();

    public LlmGatewayStatus Status { get; } = new(LlmGatewayState.Fake, "Recording gateway");

    public Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LlmModelInfo>>([]);

    public Task<ILlmConversation> StartConversationAsync(LlmConversationOptions options, CancellationToken ct)
    {
        var conversation = new ScriptedConversation(ScriptedConversation.Reply(Replies.Dequeue()));
        Conversations.Add(conversation);
        return Task.FromResult<ILlmConversation>(conversation);
    }
}

/// <summary>A gateway that takes its time to open a conversation, as a Copilot session start does.</summary>
internal sealed class SlowOpeningGateway(TimeSpan opening, string reply) : ILlmGateway
{
    public LlmGatewayStatus Status { get; } = new(LlmGatewayState.Fake, "Slow opening gateway");

    public Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LlmModelInfo>>([]);

    public async Task<ILlmConversation> StartConversationAsync(LlmConversationOptions options, CancellationToken ct)
    {
        await Task.Delay(opening, ct);
        return new ScriptedConversation(ScriptedConversation.Reply(reply));
    }
}

public class PromptStyleConversationTests
{
    [Fact]
    public async Task ThePerMoveLatencyIncludesOpeningTheConversation()
    {
        var gateway = new SlowOpeningGateway(TimeSpan.FromMilliseconds(150), "e4");
        var player = await Factory(gateway).CreateAsync(new PlayerDescriptor("llm", "fake-a~board"), Guid.NewGuid(), Side.White, default);

        var move = await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);

        // The scripted reply itself is instant, so what the attempt measured is the session start.
        Assert.False(move.Forfeit);
        Assert.True(move.Attempts[0].Latency >= TimeSpan.FromMilliseconds(140), $"latency was {move.Attempts[0].Latency}");
    }

    private static ChessPlayerFactory Factory(ILlmGateway gateway) =>
        new(gateway, Options.Create(new PlayerOptions()));

    [Fact]
    public async Task ClassicOpensOneConversationForTheWholeGame()
    {
        var gateway = new CountingGateway(new FakeLlmGateway(seed: 5));
        var player = await Factory(gateway).CreateAsync(new PlayerDescriptor("llm", "fake-a"), Guid.NewGuid(), Side.White, default);

        await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);
        await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);

        Assert.Equal(1, gateway.Opened);
    }

    [Fact]
    public async Task BoardOpensOneConversationPerMove()
    {
        var gateway = new CountingGateway(new FakeLlmGateway(seed: 5));
        var player = await Factory(gateway).CreateAsync(new PlayerDescriptor("llm", "fake-a~board"), Guid.NewGuid(), Side.White, default);
        Assert.Equal(0, gateway.Opened);

        await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);
        await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);

        Assert.Equal(2, gateway.Opened);
    }

    [Fact]
    public async Task ThinkRetriesStayInTheConversationOfTheirMove()
    {
        var inner = new FakeLlmGateway(seed: 5);
        inner.Script("fake-a", "garbage", "Plan: develop\nMove: e4");
        var gateway = new CountingGateway(inner);
        var player = await Factory(gateway).CreateAsync(new PlayerDescriptor("llm", "fake-a~think"), Guid.NewGuid(), Side.White, default);

        var move = await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);

        Assert.Equal("e4", move.San);
        Assert.Equal(2, move.Attempts.Count);
        Assert.Equal(1, gateway.Opened);
    }

    [Fact]
    public async Task ThinkCarriesThePlanOfTheLastMoveIntoTheNextPrompt()
    {
        var gateway = new RecordingGateway();
        gateway.Replies.Enqueue("Analysis: open the centre.\nPlan: develop the knight\nMove: e4");
        gateway.Replies.Enqueue("Plan: answer in the centre\nMove: e5");
        var player = await Factory(gateway).CreateAsync(new PlayerDescriptor("llm", "fake-a~think"), Guid.NewGuid(), Side.White, default);

        var first = await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);
        var second = await player.ChooseMoveAsync(PlayerTestData.RequestFor(PlayerTestData.FenAfter("e4"), ["e4"]), default);

        Assert.Equal("Analysis: open the centre.\nPlan: develop the knight\nMove: e4", first.Attempts[0].RawReply);
        Assert.Equal("e5", second.San);
        Assert.Equal(2, gateway.Conversations.Count);
        Assert.DoesNotContain("Your plan from your last move", gateway.Conversations[0].Prompts[0]);
        Assert.Contains("Your plan from your last move: develop the knight", gateway.Conversations[1].Prompts[0]);
    }

    [Fact]
    public async Task StrategyCarriesItsNotesTheOpponentsMoveAndItsEarlierPlans()
    {
        var gateway = new RecordingGateway();
        gateway.Replies.Enqueue("Analysis: open the centre.\nStrategy: control the centre\nPlan: e4, Nf3, Bc4\nExpect: e5\nWatch: the f2 pawn\nMove: e4");
        gateway.Replies.Enqueue("My notes hold: keep.\nPlan: Nf3, Bc4, O-O\nExpect: Nc6\nWatch: the e4 pawn\nMove: Nf3");
        gateway.Replies.Enqueue("Move: Bc4");
        var player = await Factory(gateway).CreateAsync(new PlayerDescriptor("llm", "fake-a~strategy"), Guid.NewGuid(), Side.White, default);

        await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);
        string[] afterTwo = ["e4", "c5"];
        await player.ChooseMoveAsync(PlayerTestData.RequestFor(PlayerTestData.FenAfter(afterTwo), afterTwo), default);
        string[] afterFour = ["e4", "c5", "Nf3", "d6"];
        var third = await player.ChooseMoveAsync(PlayerTestData.RequestFor(PlayerTestData.FenAfter(afterFour), afterFour), default);

        Assert.Equal("Bc4", third.San);
        Assert.Equal(3, gateway.Conversations.Count);
        Assert.DoesNotContain("Your notes from move", gateway.Conversations[0].Prompts[0]);
        Assert.Contains(string.Join('\n',
            "You are playing a game of chess. It is White to move.",
            "Your notes from move 1:",
            "Strategy: control the centre",
            "Plan: e4, Nf3, Bc4",
            "Expect: e5",
            "Watch: the f2 pawn",
            "Your opponent's last move: c5",
            "Position (FEN): "), gateway.Conversations[1].Prompts[0]);

        // The second reply restated no strategy, so the first one stays; its plan moved to the earlier plans.
        Assert.Contains(string.Join('\n',
            "Your notes from move 2:",
            "Strategy: control the centre",
            "Plan: Nf3, Bc4, O-O",
            "Expect: Nc6",
            "Watch: the e4 pawn",
            "Your earlier plans, newest first:",
            "- move 1: e4, Nf3, Bc4",
            "Your opponent's last move: d6",
            "Position (FEN): "), gateway.Conversations[2].Prompts[0]);
    }

    [Fact]
    public async Task APerMoveStyleCannotBeGivenAConversationForTheGame()
    {
        var gateway = new FakeLlmGateway(seed: 5);
        var conversation = await gateway.StartConversationAsync(
            new LlmConversationOptions("fake-a", PromptStyles.Find("board")!.SystemPrompt, TimeSpan.FromSeconds(5)), default);

        Assert.Throws<ArgumentException>(() =>
            new LlmChessPlayer(new PlayerDescriptor("llm", "fake-a~board"), conversation, 3, PromptStyles.Find("board")));
    }

    [Fact]
    public async Task DeepStrategyCarriesItsChallengedDecisionAndTheOpponentsMove()
    {
        var gateway = new RecordingGateway();
        gateway.Replies.Enqueue(
            "Strategy: control the centre\nCandidates: e4: ...e5, risk d5; d4: ...d5, risk c5; Nf3: ...d5, risk slow\n" +
            "Plan: e4, Nf3, Bc4\nExpect: e5\nWatch: the f2 pawn\nTrigger: abandon if the centre is closed\nMove: e4");
        gateway.Replies.Enqueue(
            "The old plan still holds.\nCandidates: Nf3: ...Nc6, risk d5; Bc4: ...Nf6, risk castling; d3: ...Nf6, risk slow\n" +
            "Plan: Nf3, Bc4\nExpect: Nc6\nWatch: the e4 pawn\nTrigger: abandon if e4 cannot be held\nMove: Nf3");
        var player = await Factory(gateway).CreateAsync(
            new PlayerDescriptor("llm", "fake-a~deep-strategy"), Guid.NewGuid(), Side.White, default);

        await player.ChooseMoveAsync(PlayerTestData.StartRequest(), default);
        string[] history = ["e4", "e5"];
        var second = await player.ChooseMoveAsync(PlayerTestData.RequestFor(PlayerTestData.FenAfter(history), history), default);

        Assert.Equal("Nf3", second.San);
        Assert.Contains("Your deep-strategy notes from move 1:", gateway.Conversations[1].Prompts[0]);
        Assert.Contains("Candidates: e4: ...e5, risk d5", gateway.Conversations[1].Prompts[0]);
        Assert.Contains("Trigger: abandon if the centre is closed", gateway.Conversations[1].Prompts[0]);
        Assert.Contains("Your opponent's last move: e5", gateway.Conversations[1].Prompts[0]);
    }
}
