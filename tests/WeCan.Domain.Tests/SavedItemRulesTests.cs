using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class SavedItemRulesTests
{
    [Fact]
    public void EveryTypeHasItsOwnCodeAndFeature()
    {
        var types = Enum.GetValues<SavedItemType>();
        Assert.All(types, type => Assert.Equal(type, SavedItemRules.Parse(SavedItemRules.Code(type))));
        Assert.Equal(types.Length, types.Select(SavedItemRules.Feature).Distinct().Count());
        Assert.DoesNotContain(DiscoveryFeature.People, types.Select(SavedItemRules.Feature));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Place")]
    [InlineData("4")]
    [InlineData("profile")]
    public void OtherTextIsNoType(string? code) => Assert.Null(SavedItemRules.Parse(code));

    [Fact]
    public void EveryFeatureHasItsOwnCode()
    {
        var features = Enum.GetValues<DiscoveryFeature>();
        Assert.Equal(7, features.Select(DiscoveryFeatureCodes.Code).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => DiscoveryFeatureCodes.Code(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SavedItemRules.Code(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SavedItemRules.Feature(0));
    }
}
