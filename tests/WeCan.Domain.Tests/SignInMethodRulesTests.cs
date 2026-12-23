using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class SignInMethodRulesTests
{
    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(true, 2, true)]
    [InlineData(false, 2, true)]
    [InlineData(false, 1, false)]
    [InlineData(true, 0, false)]
    [InlineData(false, 0, false)]
    public void AnAccountAlwaysKeepsAWayToSignIn(bool hasPassword, int linked, bool allowed) =>
        Assert.Equal(allowed, SignInMethodRules.CanUnlink(hasPassword, linked));

    [Fact]
    public void ANegativeCountIsAProgrammingError() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SignInMethodRules.CanUnlink(true, -1));

    [Fact]
    public void ApiNamesRoundTripAndNothingElseIsAProvider()
    {
        foreach (var provider in Enum.GetValues<ExternalProvider>())
        {
            Assert.Equal(provider, SignInMethodRules.FromApiName(SignInMethodRules.ApiName(provider)));
        }

        Assert.Null(SignInMethodRules.FromApiName("Google"));
        Assert.Null(SignInMethodRules.FromApiName(" google"));
        Assert.Null(SignInMethodRules.FromApiName(null));
    }

    [Fact]
    public void TheWindowsAreShort()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), SignInMethodRules.LinkOfferLifetime);
        Assert.Equal(TimeSpan.FromMinutes(10), SignInMethodRules.RecentSignIn);
    }
}
