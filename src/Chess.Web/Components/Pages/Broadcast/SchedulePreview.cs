using Chess.Web.Api;
using Chess.Web.Components.Pages.Tournaments;
namespace Chess.Web.Components.Pages.Broadcast;

/// <summary>One model of a broadcast: how many sides it plays and what they are estimated to cost together. Null is unknown.</summary>
public sealed record ModelCostRow(string ModelId, int Sides, double? Credits, double? Usd, string? Basis, int? SampleMoves);

/// <summary>One game of a broadcast with its estimated cost, which is the sum of its two sides. Null is unknown (a side has no price).</summary>
public sealed record GameCostRow(SlotDto Slot, double? Credits, double? Usd);

/// <summary>
/// The cost reading of a saved broadcast. The API estimates per model for the whole broadcast; a game's cost is each of its two
/// models' estimate divided by the sides that model plays, so the games add up to the broadcast's total. Pure: no I/O.
/// </summary>
public static class SchedulePreview
{
    public static IReadOnlyList<ModelCostRow> Models(IReadOnlyList<ModelPremiumEstimateDto> estimates, IReadOnlyList<SlotDto> slots)
    {
        var sides = SidesOf(slots);
        return [.. estimates.Select(e => new ModelCostRow(e.ModelId, sides.GetValueOrDefault(e.ModelId), Credits(e), Usd(e), e.TokenBasis, e.SampleMoves))];
    }

    public static IReadOnlyList<GameCostRow> Games(IReadOnlyList<ModelPremiumEstimateDto> estimates, IReadOnlyList<SlotDto> slots)
    {
        var sides = SidesOf(slots);
        var byModel = estimates.ToDictionary(e => e.ModelId, StringComparer.Ordinal);
        return [.. slots.OrderBy(slot => slot.Index).Select(slot =>
        {
            var white = Side(slot.White.ModelId, byModel, sides);
            var black = Side(slot.Black.ModelId, byModel, sides);
            return new GameCostRow(slot,
                white.Credits is { } wc && black.Credits is { } bc ? wc + bc : null,
                white.Usd is { } wu && black.Usd is { } bu ? wu + bu : null);
        })];
    }

    /// <summary>The sum over the models that have a price, and how many models have none.</summary>
    public static (double Credits, double Usd, int Unpriced) Total(IReadOnlyList<ModelCostRow> models) =>
        (models.Sum(m => m.Credits ?? 0), models.Sum(m => m.Usd ?? 0), models.Count(m => m.Credits is null));

    private static (double? Credits, double? Usd) Side(string modelId, Dictionary<string, ModelPremiumEstimateDto> byModel, Dictionary<string, int> sides)
    {
        if (IsRandom(modelId))
        {
            return (0, 0);
        }

        var n = sides.GetValueOrDefault(modelId);
        if (n == 0 || !byModel.TryGetValue(modelId, out var estimate))
        {
            return (null, null);
        }

        return (Credits(estimate) / n, Usd(estimate) / n);
    }

    private static Dictionary<string, int> SidesOf(IReadOnlyList<SlotDto> slots) => slots
        .SelectMany(slot => new[] { slot.White.ModelId, slot.Black.ModelId })
        .GroupBy(id => id, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    // The random player costs nothing and the API gives it no estimate.
    private static bool IsRandom(string playerId) => PromptStyleChoices.ModelOf(playerId) == PlanPlanner.RandomModelId;

    private static double? Credits(ModelPremiumEstimateDto e) => e.EstimatedAiCredits;

    private static double? Usd(ModelPremiumEstimateDto e) => e.EstimatedUsd;
}
