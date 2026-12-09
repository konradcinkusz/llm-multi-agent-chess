using Chess.Api.Benchmarks;
using Chess.Api.Players;
using Chess.Api.Players.Prompts;
using Chess.Engine;
using Xunit;

namespace Chess.Api.Tests.Players;

public class PromptStylesTests
{
    /// <summary>The classic prompt version as the benchmark fingerprints carried it before styles existed (ADR-015: byte-identical texts).</summary>
    private const string ClassicVersion = "sha256:9b00ea00ef62";

    [Fact]
    public void TheClassicVersionIsTheOneTheFingerprintsAlreadyCarry()
    {
        Assert.Equal(ClassicVersion, BenchmarkFingerprint.PromptVersion());
        Assert.Equal(ClassicVersion, PromptStyles.VersionOf(PromptStyles.Classic));
    }

    [Fact]
    public void TheClassicMovePromptIsTodaysTextByteForByte()
    {
        var request = new MoveRequest(Guid.Empty, 0, ChessBoard.StartingPosition().ToFen(), ["e4", "d4"], []);

        var prompt = PromptStyles.Classic.Build(request, plan: null);

        Assert.Equal(string.Join('\n',
            "You are playing a game of chess. It is White to move.",
            "Position (FEN): rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
            "Last moves: none",
            "Legal moves: e4, d4",
            "Answer with one move in SAN only."), prompt);
        Assert.Equal("You are playing a game of chess against another language model. " +
            "Each reply is a single move in standard algebraic notation (SAN) and nothing else.", PromptStyles.Classic.SystemPrompt);
    }

    [Fact]
    public void TheStylesAreListedClassicFirstAndEachHasItsOwnVersion()
    {
        Assert.Equal(["classic", "board", "think", "strategy", "deep-strategy"], PromptStyles.All.Select(s => s.Id));
        var versions = PromptStyles.All.Select(PromptStyles.VersionOf).ToList();
        Assert.Equal(5, versions.Distinct().Count());
        Assert.All(versions, v => Assert.Matches("^sha256:[0-9a-f]{12}$", v));
    }

    [Fact]
    public void TheBoardPromptIsTheGoldenTextForTheStartPosition()
    {
        // The legal moves are the engine's, and the style sorts them alphabetically (ordinal).
        var request = PlayerTestData.StartRequest();

        var prompt = PromptStyles.Find("board")!.Build(request, plan: null);

        Assert.Equal(string.Join('\n',
            "You are playing a game of chess. It is White to move.",
            "Position (FEN): rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
            "Board (rank 8 at the top, White in upper case):",
            "8 r n b q k b n r",
            "7 p p p p p p p p",
            "6 . . . . . . . .",
            "5 . . . . . . . .",
            "4 . . . . . . . .",
            "3 . . . . . . . .",
            "2 P P P P P P P P",
            "1 R N B Q K B N R",
            "  a b c d e f g h",
            "White: Ke1, Qd1, Ra1, Rh1, Bc1, Bf1, Nb1, Ng1, pawns a2, b2, c2, d2, e2, f2, g2, h2",
            "Black: Ke8, Qd8, Ra8, Rh8, Bc8, Bf8, Nb8, Ng8, pawns a7, b7, c7, d7, e7, f7, g7, h7",
            "Material: White 39, Black 39 (pawn 1, knight and bishop 3, rook 5, queen 9). Balance: level.",
            "Game (PGN moves): none",
            "Legal moves: Na3, Nc3, Nf3, Nh3, a3, a4, b3, b4, c3, c4, d3, d4, e3, e4, f3, f4, g3, g4, h3, h4",
            "Answer with one move in SAN only."), prompt);
    }

    [Fact]
    public void TheBoardPromptGivesTheWholeGameAndNoEngineHelp()
    {
        var history = new[] { "e4", "e5", "Nf3" };
        var fen = PlayerTestData.FenAfter(history);
        var request = PlayerTestData.RequestFor(fen, history);

        var prompt = PromptStyles.Find("board")!.Build(request, plan: null);

        Assert.Contains("Game (PGN moves): 1. e4 e5 2. Nf3", prompt);
        Assert.Single(prompt.Split('\n'), line => line.StartsWith("Legal moves:", StringComparison.Ordinal));
        Assert.DoesNotContain("attack", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("best", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheThinkPromptCarriesThePlanOnlyWhenThereIsOne()
    {
        var request = PlayerTestData.StartRequest();
        var think = PromptStyles.Find("think")!;

        Assert.DoesNotContain("Your plan from your last move", think.Build(request, plan: null));
        Assert.Contains("Your plan from your last move: keep the rook active",
            think.Build(request, plan: "keep the rook active"));
        Assert.Contains("`Move: <SAN>`", think.Build(request, plan: null));
    }

    [Theory]
    [InlineData("Analysis: the knight is free.\nPlan: develop the knight\nMove: Nf3", "Nf3")]
    [InlineData("Move: e5\nRe-checking the options.\nMove: Nf3", "Nf3")]
    [InlineData("move: Nf3", "Nf3")]
    [InlineData("Nf3", "Nf3")]
    [InlineData("**Move:** Nf3", "Nf3")]
    [InlineData("Move: **Nf3**", "Nf3")]
    [InlineData("- Move: Nf3", "Nf3")]
    [InlineData("1. **Move:** Nf3", "Nf3")]
    [InlineData("> Move: Nf3", "Nf3")]
    [InlineData("Analysis.\n```\nMove: Nf3\n```", "Nf3")]
    public void TheMoveIsTheTextAfterTheLastMoveLine(string reply, string expected)
    {
        Assert.Equal(expected, PromptStyles.Find("think")!.MoveText(reply));
    }

    [Theory]
    [InlineData("**Plan:** castle and push the c-pawn", "castle and push the c-pawn")]
    [InlineData("- Plan: castle", "castle")]
    [InlineData("Plan: **castle**\nMove: O-O", "castle")]
    public void TheMarkdownAroundThePlanLabelAndValueIsIgnored(string reply, string expected)
    {
        Assert.Equal(expected, PromptStyles.Find("think")!.PlanOf(reply));
    }

    [Fact]
    public void AReplyWithNoMoveLineIsReadWhole()
    {
        var reply = "I would like to develop my pieces.";

        var move = PromptStyles.Find("think")!.MoveText(reply);

        Assert.Equal(reply, move);
        var board = new ChessBoard();
        board.LoadFen(ChessBoard.StartingPosition().ToFen());
        Assert.Equal(RejectionClassifier.Unparseable, RejectionClassifier.Classify(board, move).Kind);
    }

    [Fact]
    public void ThePlanIsTheLastPlanLineAndIsCappedAt300Characters()
    {
        var think = PromptStyles.Find("think")!;
        var overlong = new string('x', 400);

        Assert.Equal("castle", think.PlanOf("Plan: develop\nPlan: castle\nMove: O-O"));
        Assert.Null(think.PlanOf("Move: e4"));
        Assert.Equal(300, think.PlanOf($"Plan: {overlong}\nMove: e4")!.Length);
    }

    [Fact]
    public void TheCorrectiveNamesTheRejectedMoveAndAsksForTheTwoLines()
    {
        var text = PromptStyles.Find("think")!.Corrective("Qxf7", ["e4", "Nf3"]);

        Assert.StartsWith("'Qxf7' is not a legal move.\nLegal moves: e4, Nf3\n", text, StringComparison.Ordinal);
        Assert.Contains("`Plan: <one sentence>`", text);
        Assert.Contains("`Move: <SAN>`", text);
    }

    [Fact]
    public void TheStrategyPromptAsksForTheFiveLinesAndGivesNoEngineHelp()
    {
        var strategy = PromptStyles.Find("strategy")!;
        var history = new[] { "e4", "e5", "Nf3" };
        var request = PlayerTestData.RequestFor(PlayerTestData.FenAfter(history), history);

        var prompt = strategy.Build(request, plan: null);

        Assert.DoesNotContain("Your notes from move", prompt);
        Assert.DoesNotContain("Your opponent's last move", prompt);
        Assert.Contains("Game (PGN moves): 1. e4 e5 2. Nf3", prompt);
        Assert.Single(prompt.Split('\n'), line => line.StartsWith("Legal moves:", StringComparison.Ordinal));
        foreach (var label in new[] { "`Strategy: ", "`Plan: ", "`Expect: ", "`Watch: ", "`Move: <SAN>`" })
        {
            Assert.Contains(label, prompt);
            Assert.Contains(label, strategy.Corrective("Qxf7", ["e4", "Nf3"]));
        }

        Assert.DoesNotContain("hanging", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("best", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("'Qxf7' is not a legal move.\nLegal moves: e4, Nf3\n", strategy.Corrective("Qxf7", ["e4", "Nf3"]), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStrategyNotesAreNumberedByTheMoveAndReadPastMarkdown()
    {
        var strategy = PromptStyles.Find("strategy")!;
        var history = new[] { "e4", "e5", "Nf3" };
        var request = PlayerTestData.RequestFor(PlayerTestData.FenAfter(history), history);

        var notes = strategy.Remember("**Strategy:** attack the king\n- Plan: Nc6, Nf6\nExpect: **Bc4**\nMove: Nc6", previous: null, request);

        Assert.Equal("Your notes from move 2:\nStrategy: attack the king\nPlan: Nc6, Nf6\nExpect: Bc4", notes);
        Assert.Equal("Nc6", strategy.MoveText("Strategy: x\nMove: Nc6"));
    }

    [Fact]
    public void AStrategyReplyWithNoNotesKeepsTheNotesItHad()
    {
        var strategy = PromptStyles.Find("strategy")!;
        var request = PlayerTestData.StartRequest();
        var notes = strategy.Remember("Strategy: hold the centre\nPlan: e4, d4\nMove: e4", previous: null, request);

        Assert.Equal(notes, strategy.Remember("Move: d4", notes, request));
        Assert.Null(strategy.Remember("e4", previous: null, request));
    }

    [Fact]
    public void TheStrategyNotesAreCappedAndKeepFourEarlierPlans()
    {
        var strategy = PromptStyles.Find("strategy")!;
        var request = PlayerTestData.StartRequest();
        var overlong = new string('x', 400);

        string? notes = null;
        for (var move = 1; move <= 7; move++)
        {
            notes = strategy.Remember($"Strategy: {overlong}\nPlan: plan {move} {overlong}\nMove: e4", notes, request);
        }

        var lines = notes!.Split('\n');
        Assert.Equal(StrategyPromptStyle.FieldLimit, lines[1].Length - "Strategy: ".Length);
        Assert.Equal(StrategyPromptStyle.FieldLimit, lines[2].Length - "Plan: ".Length);
        var journal = lines.SkipWhile(line => line != "Your earlier plans, newest first:").Skip(1).ToList();
        Assert.Equal(StrategyPromptStyle.JournalEntries, journal.Count);
        Assert.StartsWith("- move 1: plan 6 ", journal[0], StringComparison.Ordinal);
        Assert.StartsWith("- move 1: plan 3 ", journal[^1], StringComparison.Ordinal);
        Assert.All(journal, line => Assert.Equal("- move 1: ".Length + StrategyPromptStyle.JournalEntryLimit, line.Length));
    }

    [Fact]
    public void TheDeepStrategyPromptChallengesThreeCandidatesAndHasNoEngineHelp()
    {
        var deep = PromptStyles.Find("deep-strategy")!;
        var request = PlayerTestData.StartRequest();

        var prompt = deep.Build(request, plan: null);

        Assert.Contains("Examine three legal candidates.", prompt);
        Assert.Contains("compare the opponent's actual move with Expect", prompt);
        foreach (var label in new[] { "`Strategy: ", "`Candidates: ", "`Plan: ", "`Expect: ", "`Watch: ", "`Trigger: ", "`Move: <SAN>`" })
        {
            Assert.Contains(label, prompt);
            Assert.Contains(label, deep.Corrective("Qxf7", ["e4", "Nf3"]));
        }

        Assert.DoesNotContain("best move", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stockfish", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeepStrategyKeepsTheFullDecisionAndABoundedJournal()
    {
        var deep = PromptStyles.Find("deep-strategy")!;
        var request = PlayerTestData.StartRequest();
        string? notes = null;
        for (var move = 1; move <= 6; move++)
        {
            notes = deep.Remember(
                $"Strategy: control the centre\nCandidates: candidate {move} with reply and risk\nPlan: plan {move}\n" +
                $"Expect: reply {move}\nWatch: threat {move}\nTrigger: change {move}\nMove: e4",
                notes, request);
        }

        var latest = notes!.Split('\n');
        Assert.Contains("Candidates: candidate 6 with reply and risk", latest);
        Assert.Contains("Plan: plan 6", latest);
        Assert.Contains("Trigger: change 6", latest);
        var journal = latest.SkipWhile(line => line != "Your earlier deep decisions, newest first:").Skip(1).ToList();
        Assert.Equal(DeepStrategyPromptStyle.JournalEntries, journal.Count);
        Assert.StartsWith("- move 1: plan 5 | trigger: change 5", journal[0], StringComparison.Ordinal);
    }

    [Fact]
    public void DeepStrategyRetainsOmittedFieldsButNotUnstructuredReplyText()
    {
        var deep = PromptStyles.Find("deep-strategy")!;
        var request = PlayerTestData.StartRequest();
        var notes = deep.Remember(
            "Strategy: control the centre\nCandidates: e4, d4, Nf3\nPlan: develop\nExpect: e5\nWatch: f2\nTrigger: centre breaks\nMove: e4",
            previous: null, request);

        var partial = deep.Remember("Plan: castle\nMove: Nf3", notes, request);

        Assert.Contains("Strategy: control the centre", partial);
        Assert.Contains("Candidates: e4, d4, Nf3", partial);
        Assert.Contains("Plan: castle", partial);
        Assert.Contains("Trigger: centre breaks", partial);
        Assert.Equal(notes, deep.Remember("Nf3", notes, request));
    }

    [Fact]
    public void TheOtherStylesCarryOnlyThePlanOfTheReply()
    {
        var think = PromptStyles.Find("think")!;

        Assert.Equal("castle", think.Remember("Plan: castle\nMove: O-O", previous: "develop", PlayerTestData.StartRequest()));
        Assert.Null(PromptStyles.Classic.Remember("e4", previous: null, PlayerTestData.StartRequest()));
    }

    [Fact]
    public void ClassicAndBoardReadTheWholeReply()
    {
        const string reply = "e4";

        Assert.Equal(reply, PromptStyles.Classic.MoveText(reply));
        Assert.Equal(reply, PromptStyles.Find("board")!.MoveText(reply));
        Assert.Null(PromptStyles.Classic.PlanOf(reply));
    }
}
