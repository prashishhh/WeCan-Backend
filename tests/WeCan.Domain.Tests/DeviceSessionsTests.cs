using WeCan.Domain.Features.Login;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class DeviceSessionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RefreshTokenLastsTheIdleLifetimeEarlyInASession() =>
        Assert.Equal(DeviceSessions.IdleLifetime, DeviceSessions.RefreshLifetime(Now, Now + DeviceSessions.AbsoluteLifetime));

    [Fact]
    public void RefreshTokenNeverOutlivesTheSession() =>
        Assert.Equal(TimeSpan.FromDays(4), DeviceSessions.RefreshLifetime(Now, Now + TimeSpan.FromDays(4)));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void EndedSessionGetsNoRefreshToken(int minutesLeft) =>
        Assert.Null(DeviceSessions.RefreshLifetime(Now, Now + TimeSpan.FromMinutes(minutesLeft)));

    [Fact]
    public void SelectionTokensAreWellFormedAndUnique()
    {
        var first = DeviceSessions.NewSelectionToken();
        var second = DeviceSessions.NewSelectionToken();

        Assert.True(DeviceSessions.IsWellFormedSelectionToken(first));
        Assert.Equal(43, first.Length);
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void MalformedSelectionTokensAreRejected(string? token) =>
        Assert.False(DeviceSessions.IsWellFormedSelectionToken(token));

    [Fact]
    public void LimitsMatchDecisionThree()
    {
        Assert.Equal(5, DeviceSessions.MaxActive);
        Assert.Equal(TimeSpan.FromDays(30), DeviceSessions.IdleLifetime);
        Assert.Equal(TimeSpan.FromDays(90), DeviceSessions.AbsoluteLifetime);
        // The database refuses choices over 10 minutes, so the domain value must stay inside that bound.
        Assert.InRange(DeviceSessions.SelectionLifetime, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));
    }
}
