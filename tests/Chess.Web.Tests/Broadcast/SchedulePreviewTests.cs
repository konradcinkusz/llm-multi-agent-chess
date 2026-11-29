using Chess.Web.Api;
using Chess.Web.Components.Pages.Broadcast;
using Xunit;

namespace Chess.Web.Tests.Broadcast;

/// <summary>The cost reading of a saved broadcast: per model, per game and in total.</summary>
public class SchedulePreviewTests
{
    private static SlotDto Slot(int index, string white, string black) => new(
        Guid.NewGuid(), index, new PlayerSpec("llm", white), new PlayerSpec("llm", black),
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "pending", null);

    private static ModelPremiumEstimateDto Estimate(string id, double? usd) =>
        new(id, null, usd is null ? null : usd * 100, usd, "assumed");

    [Fact]
    public void AGamesCostIsItsTwoModelsEstimateSharedOverTheSidesTheyPlayAndTheGamesAddUpToTheTotal()
    {
        // a plays 3 sides ($3.00 in all, $1.00 a side), b plays 1 side ($0.50), c plays 2 sides ($4.00, $2.00 a side).
        var slots = new[] { Slot(0, "a", "b"), Slot(1, "c", "a"), Slot(2, "c", "a") };
        var estimates = new[] { Estimate("a", 3), Estimate("b", 0.5), Estimate("c", 4) };

        var games = SchedulePreview.Games(estimates, slots);
        var total = SchedulePreview.Total(SchedulePreview.Models(estimates, slots));

        Assert.Equal(new double?[] { 1.5, 3, 3 }, games.Select(g => g.Usd).ToArray());
        Assert.Equal(7.5, total.Usd);
        Assert.Equal(games.Sum(g => g.Usd!.Value), total.Usd, 9);
        Assert.Equal(750, total.Credits, 9);
    }

    [Fact]
    public void ModelRowsCountTheSidesEachModelPlays()
    {
        var slots = new[] { Slot(0, "a", "b"), Slot(1, "a", "b"), Slot(2, "a", "c") };
        var rows = SchedulePreview.Models([Estimate("a", 3), Estimate("b", 2), Estimate("c", 1)], slots);

        Assert.Equal(new[] { 3, 2, 1 }, rows.Select(r => r.Sides).ToArray());
    }

    [Fact]
    public void AGameWithAnUnpricedModelHasNoCostAndTheTotalCountsTheModelWithoutAPrice()
    {
        var slots = new[] { Slot(0, "a", "b"), Slot(1, "a", "a") };
        var estimates = new[] { Estimate("a", 3), Estimate("b", null) };

        var games = SchedulePreview.Games(estimates, slots);
        var total = SchedulePreview.Total(SchedulePreview.Models(estimates, slots));

        Assert.Null(games[0].Usd);
        Assert.Equal(2, games[1].Usd);
        Assert.Equal(1, total.Unpriced);
        Assert.Equal(3, total.Usd);
    }

    [Fact]
    public void TheRandomPlayerCostsNothing()
    {
        var random = PlanPlanner.RandomModelId;
        var slots = new[] { Slot(0, "a", random) };

        var games = SchedulePreview.Games([Estimate("a", 2)], slots);

        Assert.Equal(2, games[0].Usd);
    }
}
