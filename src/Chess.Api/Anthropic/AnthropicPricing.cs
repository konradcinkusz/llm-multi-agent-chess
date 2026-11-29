using System.Text.RegularExpressions;

namespace Chess.Api.Anthropic;

/// <summary>The price of one million tokens of a model, in US dollars.</summary>
public sealed class AnthropicPrice
{
    public double UsdPerMillionInput { get; set; }

    public double UsdPerMillionOutput { get; set; }
}

/// <summary>
/// The prices of the Anthropic models. The Anthropic API lists models but never prices (<c>GET /v1/models</c> has no price
/// field), so the prices come from this table, which follows Anthropic's pricing page
/// (https://platform.claude.com/docs/en/about-claude/pricing, base input and output, read 2026-11-29), and from
/// <c>Arena:Anthropic:Prices</c>, which wins. A model in neither has no price: prices are never guessed (03 §12.1).
/// A price belongs to one model id, or to that id with a date suffix (<c>claude-haiku-4-5-20251001</c>), never to a prefix.
/// </summary>
public static partial class AnthropicPricing
{
    /// <summary>Haiku 5.5 costs more above 100,000 prompt tokens ($0.50 and $2.50); a chess move prompt is far below that.</summary>
    public static readonly IReadOnlyDictionary<string, AnthropicPrice> Defaults = new Dictionary<string, AnthropicPrice>(StringComparer.Ordinal)
    {
        ["claude-fable-5-2"] = Price(8, 40),
        ["claude-fable-5-1"] = Price(10, 50),
        ["claude-fable-5"] = Price(10, 50),
        ["claude-opus-5-5"] = Price(4, 20),
        ["claude-opus-5"] = Price(5, 25),
        ["claude-opus-4-8"] = Price(5, 25),
        ["claude-opus-4-7"] = Price(5, 25),
        ["claude-opus-4-6"] = Price(5, 25),
        ["claude-opus-4-5"] = Price(5, 25),
        ["claude-sonnet-5-5"] = Price(2, 10),
        ["claude-sonnet-5"] = Price(2, 10),
        ["claude-sonnet-4-6"] = Price(3, 15),
        ["claude-sonnet-4-5"] = Price(3, 15),
        ["claude-haiku-5-5"] = Price(0.10, 0.50),
        ["claude-haiku-4-5"] = Price(1, 5),
    };

    /// <returns>The price of <paramref name="modelId"/> (from <paramref name="overrides"/> first), or null when it has none.</returns>
    public static AnthropicPrice? Find(string modelId, IReadOnlyDictionary<string, AnthropicPrice>? overrides)
    {
        var undated = DateSuffix().Replace(modelId, "");
        foreach (var table in new[] { overrides, Defaults })
        {
            if (table is null)
            {
                continue;
            }

            foreach (var id in new[] { modelId, undated })
            {
                if (table.TryGetValue(id, out var price) && price.UsdPerMillionInput > 0 && price.UsdPerMillionOutput > 0)
                {
                    return price;
                }
            }
        }

        return null;
    }

    private static AnthropicPrice Price(double input, double output) => new() { UsdPerMillionInput = input, UsdPerMillionOutput = output };

    [GeneratedRegex(@"-\d{8}$")]
    private static partial Regex DateSuffix();
}
