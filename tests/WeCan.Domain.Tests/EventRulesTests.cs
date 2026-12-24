using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class EventRulesTests
{
    [Fact]
    public void EveryValueHasItsOwnCode()
    {
        foreach (var visibility in Enum.GetValues<EventVisibility>())
        {
            Assert.Equal(visibility, EventCodes.ParseVisibility(EventCodes.Code(visibility)));
        }

        Assert.Null(EventCodes.ParseVisibility("Public"));
        Assert.Null(EventCodes.ParseVisibility(null));
        Assert.Equal(["draft", "waiting_for_check", "published", "completed", "cancelled"],
            Enum.GetValues<EventState>().Select(EventCodes.Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => EventCodes.Code((EventState)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => EventCodes.Code((EventVisibility)9));
        Assert.Equal(ReportTarget.Event, ReportCodes.ParseTarget(ReportCodes.Code(ReportTarget.Event)));
        Assert.True(ReportRules.Fits(ReportTarget.Event, ReportReason.Scam));
        Assert.False(ReportRules.Fits(ReportTarget.Event, ReportReason.IncorrectPlaceData));
    }

    [Theory]
    [InlineData("https://meet.example.com/abc?x=1", true)]
    [InlineData(" https://zoom.us/j/123 ", true)]
    [InlineData("http://meet.example.com/abc", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("meet.example.com/abc", false)]
    [InlineData("https://localhost/abc", false)]
    [InlineData("https://192.168.1.1/abc", false)]
    [InlineData("https://bank.example.com@evil.example/", false)]
    [InlineData("https://meet.example.com/a b", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ALinkIsAnHttpsAddressOfANamedSite(string? input, bool expected) =>
        Assert.Equal(expected, OnlineLink.TryCreate(input) is not null);

    [Fact]
    public void ALinkHasALongestLength()
    {
        const string Start = "https://meet.example.com/";
        Assert.NotNull(OnlineLink.TryCreate(Start + new string('a', OnlineLink.MaxLength - Start.Length)));
        Assert.Null(OnlineLink.TryCreate(Start + new string('a', OnlineLink.MaxLength - Start.Length + 1)));
    }
}
