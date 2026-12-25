using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class OwnItemRulesTests
{
    [Theory]
    [InlineData("activity", OwnItemType.Activity, DiscoveryFeature.Activities)]
    [InlineData("event", OwnItemType.Event, DiscoveryFeature.Events)]
    [InlineData("community", OwnItemType.Community, DiscoveryFeature.Communities)]
    [InlineData("opportunity", OwnItemType.Opportunity, DiscoveryFeature.Opportunities)]
    [InlineData("application", OwnItemType.Application, DiscoveryFeature.Opportunities)]
    public void EveryListHasACodeAndAFeature(string code, OwnItemType type, DiscoveryFeature feature)
    {
        Assert.Equal(type, OwnItemRules.Parse(code));
        Assert.Equal(feature, OwnItemRules.Feature(type));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Activity")]
    [InlineData("place")]
    public void AnyOtherTextIsNoList(string? code) => Assert.Null(OwnItemRules.Parse(code));

    [Fact]
    public void AnUnknownListHasNoFeature() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => OwnItemRules.Feature((OwnItemType)99));
}
