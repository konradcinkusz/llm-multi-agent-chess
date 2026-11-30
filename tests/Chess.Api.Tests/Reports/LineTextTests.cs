using Chess.Api.Reports;
using Xunit;

namespace Chess.Api.Tests.Reports;

public class LineTextTests
{
    private const string WhiteToMove23 = "r1bq1rk1/pp3ppp/2n5/8/8/5N2/PPP2PPP/R2QK2R w KQ - 0 23";
    private const string BlackToMove23 = "r1bq1rk1/pp3ppp/2n5/8/8/5N2/PPP2PPP/R2QK2R b KQ - 0 23";

    [Fact]
    public void ALineFromBlackStartsWithThreeDotsAndWhiteMovesGetTheNextNumber()
    {
        Assert.Equal("23... Qxc1+ 24. Kd2 Qd1+ 25. Ke3", LineText.Format(BlackToMove23, ["Qxc1+", "Kd2", "Qd1+", "Ke3"]));
    }

    [Fact]
    public void ALineFromWhiteStartsWithTheMoveNumberAndADot()
    {
        Assert.Equal("23. Kd2 Qd1+ 24. Ke3", LineText.Format(WhiteToMove23, ["Kd2", "Qd1+", "Ke3"]));
    }

    [Fact]
    public void AnEmptyLineIsEmptyText() => Assert.Equal("", LineText.Format(WhiteToMove23, []));

    [Fact]
    public void AFenWithoutAMoveNumberStartsAtOne() =>
        Assert.Equal("1. e4 e5", LineText.Format("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq -", ["e4", "e5"]));

    [Theory]
    [InlineData(0, "equal")]
    [InlineData(125, "White +1.25")]
    [InlineData(-40, "Black +0.40")]
    [InlineData(999, "White +9.99")]
    [InlineData(1000, "decisive for White (mate or 10+ pawns)")]
    [InlineData(-1000, "decisive for Black (mate or 10+ pawns)")]
    public void AScoreReadsFromWhitesPointOfViewInWords(int centipawns, string text) =>
        Assert.Equal(text, LineText.Eval(centipawns));

    [Fact]
    public void TheNumbersDoNotDependOnTheCulture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
            Assert.Equal("White +1.25", LineText.Eval(125));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }
}
