using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.People;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PersonChoiceRulesTests
{
    [Theory]
    [InlineData("connect", PersonChoice.Connect)]
    [InlineData("not_now", PersonChoice.NotNow)]
    [InlineData("Connect", null)]
    [InlineData("like", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void OnlyTheTwoCodesAreChoices(string? code, PersonChoice? expected) =>
        Assert.Equal(expected, PersonChoiceRules.Parse(code));

    [Fact]
    public void EveryChoiceEnds()
    {
        Assert.Equal(TimeSpan.FromDays(30), PersonChoiceRules.Lifetime(PersonChoice.NotNow));
        Assert.Equal(TimeSpan.FromDays(90), PersonChoiceRules.Lifetime(PersonChoice.Connect));
        Assert.Throws<ArgumentOutOfRangeException>(() => PersonChoiceRules.Lifetime((PersonChoice)9));
    }

    [Fact]
    public void AMatchReachesThePhoneAsAnAnswerAndNamesNobody()
    {
        Assert.Equal("connection_matched", NotificationRules.Code(NotificationKind.ConnectionMatched));
        Assert.Equal(AlertGroup.Answers, AlertRules.Group(NotificationKind.ConnectionMatched));
        Assert.Equal("You both want to connect.",
            AlertTexts.For(NotificationKind.ConnectionMatched, AlertLanguage.English).Body);
    }
}
