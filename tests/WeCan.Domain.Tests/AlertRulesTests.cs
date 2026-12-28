using WeCan.Domain.Features.Notifications;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class AlertRulesTests
{
    private static readonly NotificationKind[] Reaching =
        [.. Enum.GetValues<NotificationKind>().Where(kind => AlertRules.Group(kind) is not null)];

    [Theory]
    [InlineData(NotificationKind.MessageReceived, AlertGroup.Messages)]
    [InlineData(NotificationKind.ConnectionRequested, AlertGroup.Requests)]
    [InlineData(NotificationKind.ApplicationReceived, AlertGroup.Requests)]
    [InlineData(NotificationKind.NowInvitationReceived, AlertGroup.Invitations)]
    [InlineData(NotificationKind.ActivityDeclined, AlertGroup.Answers)]
    [InlineData(NotificationKind.EventCancelled, AlertGroup.Changes)]
    [InlineData(NotificationKind.NowPlanCancelled, AlertGroup.Changes)]
    [InlineData(NotificationKind.NowEnding, null)]
    [InlineData(NotificationKind.EventRegistrationRemoved, AlertGroup.Changes)]
    [InlineData(NotificationKind.ActivityReminder, AlertGroup.Reminders)]
    [InlineData(NotificationKind.WarningReceived, null)]
    [InlineData(NotificationKind.PhotoApproved, null)]
    [InlineData(NotificationKind.EventUpdated, null)]
    [InlineData(NotificationKind.OpportunityClosing, null)]
    public void OnlyImportantKindsReachThePhone(NotificationKind kind, AlertGroup? group) =>
        Assert.Equal(group, AlertRules.Group(kind));

    [Fact]
    public void EveryGroupHasItsOwnCode()
    {
        var groups = Enum.GetValues<AlertGroup>();
        Assert.Equal(groups.Length, groups.Select(AlertRules.Code).Distinct().Count());
        Assert.Equal(groups, Reaching.Select(kind => AlertRules.Group(kind)!.Value).Distinct().Order());
        Assert.Throws<ArgumentOutOfRangeException>(() => AlertRules.Code((AlertGroup)99));
    }

    [Fact]
    public void EveryKindHasShortWordsInBothLanguages()
    {
        foreach (var kind in Reaching)
        {
            var english = AlertTexts.For(kind, AlertLanguage.English);
            var nepali = AlertTexts.For(kind, AlertLanguage.Nepali);
            foreach (var text in new[] { english.Title, english.Body, nepali.Title, nepali.Body })
            {
                Assert.InRange(text.Length, 1, 60);
            }

            Assert.All(english.Body, letter => Assert.True(char.IsAscii(letter)));
            Assert.Contains(nepali.Body, letter => letter is >= '\u0900' and <= '\u097F');
        }
    }

    [Theory]
    [InlineData(AlertLanguage.English)]
    [InlineData(AlertLanguage.Nepali)]
    public void AKindThatStaysInTheAppHasNoWords(AlertLanguage language) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AlertTexts.For(NotificationKind.PhotoApproved, language));

    [Fact]
    public void AnUnknownLanguageIsAnError() => Assert.Throws<ArgumentOutOfRangeException>(
        () => AlertTexts.For(NotificationKind.MessageReceived, (AlertLanguage)9));

    [Fact]
    public void WhatIsAboutTheNextHoursIsDroppedSooner()
    {
        Assert.Equal(TimeSpan.FromHours(1), AlertRules.DeliveredWithin(NotificationKind.NowInvitationReceived));
        Assert.Equal(TimeSpan.FromHours(1), AlertRules.DeliveredWithin(NotificationKind.EventReminder));
        Assert.Equal(TimeSpan.FromDays(1), AlertRules.DeliveredWithin(NotificationKind.MessageReceived));
    }

    [Theory]
    [InlineData(1, null, 1)]
    [InlineData(2, null, 2)]
    [InlineData(5, null, 16)]
    [InlineData(100, null, 64)]
    [InlineData(1, 10, 10)]
    [InlineData(4, 3, 8)]
    [InlineData(1, -5, 1)]
    public void ThePauseGrows(int attempts, int? asked, int minutes) => Assert.Equal(TimeSpan.FromMinutes(minutes),
        AlertRules.Pause(attempts, asked is null ? null : TimeSpan.FromMinutes(asked.Value)));

    [Fact]
    public void ThePauseFollowsAnAttempt() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AlertRules.Pause(0, null));
}
