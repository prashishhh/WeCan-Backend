using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Notifications;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class ConnectionRulesTests
{
    [Theory]
    [InlineData("  Namaste!\r\nI hike too.  ", "Namaste!\nI hike too.")]
    [InlineData("नमस्ते", "नमस्ते")]
    public void AnIntroductionIsCleaned(string input, string expected) =>
        Assert.Equal(expected, Introduction.TryCreate(input)?.Value);

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("a\u202Eb")]
    [InlineData("a\0b")]
    [InlineData("a\uFFFDb")]
    public void AWrongIntroductionIsRefused(string? input) => Assert.Null(Introduction.TryCreate(input));

    [Fact]
    public void AnIntroductionHasAtMostTwoHundredCharacters()
    {
        Assert.NotNull(Introduction.TryCreate(new string('a', Introduction.MaxLength)));
        Assert.Null(Introduction.TryCreate(new string('a', Introduction.MaxLength + 1)));
        // Stored in form C, this text would grow past the limit.
        Assert.Null(Introduction.TryCreate(new string('\u0958', Introduction.MaxLength)));
    }

    // A request that was declined must not be forgotten before the sender may ask again.
    [Fact]
    public void AReportStaysPossibleUntilTheSenderMayAskAgain() =>
        Assert.True(ConnectionRules.KeptAfterClosing >= ConnectionRules.AskAgainAfter);

    [Fact]
    public void EveryNotificationKindHasItsOwnCode()
    {
        var kinds = Enum.GetValues<NotificationKind>();
        Assert.Equal(kinds.Length, kinds.Select(NotificationRules.Code).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => NotificationRules.Code(0));
    }

    // The app opens the page of this type, so a kind without its type would lead nowhere.
    [Fact]
    public void EveryKindOfAPlanCommunityOrListingNamesItsType()
    {
        foreach (var kind in Enum.GetValues<NotificationKind>())
        {
            var type = NotificationRules.SubjectType(kind);
            Assert.Equal(NotificationRules.Code(kind).Split('_')[0] switch
            {
                "activity" => "activity",
                "community" => "community",
                "event" => "event",
                "opportunity" or "application" => "opportunity",
                _ => null
            }, type is { } known ? SavedItemRules.Code(known) : null);
        }
    }
}
