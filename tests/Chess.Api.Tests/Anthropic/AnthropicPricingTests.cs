using Chess.Api.Anthropic;
using Xunit;

namespace Chess.Api.Tests.Anthropic;

public class AnthropicPricingTests
{
    [Theory]
    [InlineData("claude-haiku-5-5", 0.10, 0.50)]
    [InlineData("claude-sonnet-5-5", 2, 10)]
    [InlineData("claude-opus-5-5", 4, 20)]
    [InlineData("claude-opus-5", 5, 25)]
    [InlineData("claude-fable-5-2", 8, 40)]
    public void AKnownModelHasItsListedPrice(string id, double input, double output)
    {
        var price = AnthropicPricing.Find(id, null);

        Assert.NotNull(price);
        Assert.Equal(input, price.UsdPerMillionInput);
        Assert.Equal(output, price.UsdPerMillionOutput);
    }

    [Fact]
    public void ADatedIdTakesThePriceOfItsUndatedModel()
    {
        Assert.Equal(1, AnthropicPricing.Find("claude-haiku-4-5-20251001", null)!.UsdPerMillionInput);
        Assert.Equal(5, AnthropicPricing.Find("claude-opus-4-5-20251101", null)!.UsdPerMillionInput);
    }

    [Fact]
    public void ANewerModelIsNotPricedAsItsPredecessor()
    {
        Assert.Null(AnthropicPricing.Find("claude-opus-5-6", null));
        Assert.Null(AnthropicPricing.Find("claude-unknown-9", null));
    }

    [Fact]
    public void AConfiguredPriceWinsOverTheBuiltInOne()
    {
        var overrides = new Dictionary<string, AnthropicPrice>
        {
            ["claude-haiku-5-5"] = new() { UsdPerMillionInput = 0.5, UsdPerMillionOutput = 2.5 },
            ["claude-opus-5-6"] = new() { UsdPerMillionInput = 6, UsdPerMillionOutput = 30 },
        };

        Assert.Equal(0.5, AnthropicPricing.Find("claude-haiku-5-5", overrides)!.UsdPerMillionInput);
        Assert.Equal(6, AnthropicPricing.Find("claude-opus-5-6", overrides)!.UsdPerMillionInput);
        Assert.Equal(2, AnthropicPricing.Find("claude-sonnet-5-5", overrides)!.UsdPerMillionInput);
    }

    [Fact]
    public void AnIncompleteConfiguredPriceIsIgnored()
    {
        var overrides = new Dictionary<string, AnthropicPrice> { ["claude-opus-5-6"] = new() { UsdPerMillionInput = 6 } };

        Assert.Null(AnthropicPricing.Find("claude-opus-5-6", overrides));
    }
}
