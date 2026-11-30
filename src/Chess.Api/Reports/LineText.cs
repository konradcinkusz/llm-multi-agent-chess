using System.Globalization;
using System.Text;

namespace Chess.Api.Reports;

/// <summary>How the engine's lines and evaluations read in the report. Pure.</summary>
public static class LineText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A score at or beyond this is a mate or 10 pawns or more: the analyzer maps every mate to ±1000 (RATING.md §4).</summary>
    public const int Decisive = 1000;

    /// <summary>
    /// A line with its move numbers, from the position <paramref name="fen"/>: "23... Qxc1+ 24. Kd2 Qd1+" when Black is to move,
    /// "24. Kd2 Qd1+" when White is.
    /// </summary>
    public static string Format(string fen, IReadOnlyList<string> sans)
    {
        if (sans.Count == 0)
        {
            return "";
        }

        var fields = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var black = fields.Length > 1 && fields[1] == "b";
        var number = fields.Length > 5 && int.TryParse(fields[5], NumberStyles.None, Inv, out var n) ? n : 1;
        var sb = new StringBuilder();
        for (var i = 0; i < sans.Count; i++)
        {
            if (black)
            {
                sb.Append(i == 0 ? $"{number.ToString(Inv)}... " : " ").Append(sans[i]);
                number++;
            }
            else
            {
                sb.Append(i == 0 ? "" : " ").Append(number.ToString(Inv)).Append(". ").Append(sans[i]);
            }

            black = !black;
        }

        return sb.ToString();
    }

    /// <summary>A score from White's point of view in words: "White +1.25", "Black +0.40", "equal", or "decisive for White".</summary>
    public static string Eval(int centipawns) => centipawns switch
    {
        >= Decisive => "decisive for White (mate or 10+ pawns)",
        <= -Decisive => "decisive for Black (mate or 10+ pawns)",
        0 => "equal",
        > 0 => $"White +{(centipawns / 100.0).ToString("0.00", Inv)}",
        _ => $"Black +{(-centipawns / 100.0).ToString("0.00", Inv)}",
    };
}
