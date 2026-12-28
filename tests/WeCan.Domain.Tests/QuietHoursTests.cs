using System.Globalization;
using WeCan.Domain.Features.Notifications;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class QuietHoursTests
{
    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    [Theory]
    // Over midnight in Kathmandu, 5 hours 45 minutes ahead of UTC.
    [InlineData("22:00", "07:00", "Asia/Kathmandu", "2027-01-01T16:14:59Z", null)]
    [InlineData("22:00", "07:00", "Asia/Kathmandu", "2027-01-01T16:15:00Z", "2027-01-02T01:15:00Z")]
    [InlineData("22:00", "07:00", "Asia/Kathmandu", "2027-01-01T18:15:00Z", "2027-01-02T01:15:00Z")]
    [InlineData("22:00", "07:00", "Asia/Kathmandu", "2027-01-02T01:14:59Z", "2027-01-02T01:15:00Z")]
    [InlineData("22:00", "07:00", "Asia/Kathmandu", "2027-01-02T01:15:00Z", null)]
    // Within one day, and up to midnight.
    [InlineData("13:00", "14:30", "Asia/Kathmandu", "2027-01-01T07:15:00Z", "2027-01-01T08:45:00Z")]
    [InlineData("20:00", "00:00", "Asia/Kathmandu", "2027-01-01T18:14:00Z", "2027-01-01T18:15:00Z")]
    [InlineData("20:00", "00:00", "Asia/Kathmandu", "2027-01-01T18:15:00Z", null)]
    // The same moment in another country.
    [InlineData("22:00", "07:00", "Asia/Dubai", "2027-01-01T16:15:00Z", null)]
    // Berlin puts its clock forward at 02:00 and back at 03:00. The end follows the clock on the wall.
    [InlineData("22:00", "07:00", "Europe/Berlin", "2027-03-27T22:00:00Z", "2027-03-28T05:00:00Z")]
    [InlineData("22:00", "02:30", "Europe/Berlin", "2027-03-27T22:00:00Z", "2027-03-28T01:00:00Z")]
    [InlineData("22:00", "07:00", "Europe/Berlin", "2027-10-30T21:00:00Z", "2027-10-31T06:00:00Z")]
    public void TheEndIsTheNextOneOnTheClockOfThePerson(string from, string until, string zone, string now, string? end)
    {
        var hours = new QuietHours(QuietHours.ParseTime(from)!.Value, QuietHours.ParseTime(until)!.Value, zone);
        Assert.Equal(end is null ? null : At(end), hours.EndAfter(At(now)));
    }

    [Fact]
    public void AnUnknownZoneSilencesNothing() =>
        Assert.Null((QuietHours.Suggested with { TimeZone = "Nowhere/City" }).EndAfter(At("2027-01-01T20:00:00Z")));

    [Theory]
    [InlineData("00:00", true)]
    [InlineData("23:59", true)]
    [InlineData("24:00", false)]
    [InlineData("7:00", false)]
    [InlineData("07:00 PM", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ATimeHasOneForm(string? text, bool isTime)
    {
        var time = QuietHours.ParseTime(text);
        Assert.Equal(isTime, time is not null);
        Assert.Equal(isTime ? text : null, time is { } read ? QuietHours.Text(read) : null);
    }

    [Theory]
    [InlineData(NotificationKind.NowInvitationAccepted, null, true)]
    [InlineData(NotificationKind.NowPlanCancelled, null, true)]
    [InlineData(NotificationKind.NowInvitationReceived, null, false)]
    [InlineData(NotificationKind.MessageReceived, 1, false)]
    [InlineData(NotificationKind.ActivityCancelled, 12, true)]
    [InlineData(NotificationKind.ActivityCancelled, 13, false)]
    [InlineData(NotificationKind.ActivityCancelled, null, false)]
    [InlineData(NotificationKind.EventChanged, 2, true)]
    [InlineData(NotificationKind.EventReminder, 2, true)]
    [InlineData(NotificationKind.ActivityReminder, 24, false)]
    [InlineData(NotificationKind.ActivityAccepted, 2, false)]
    public void OnlyWhatWouldBeUselessLaterComesThrough(NotificationKind kind, int? startsInHours, bool through)
    {
        var now = At("2027-01-01T20:00:00Z");
        Assert.Equal(through, AlertRules.ComesThrough(kind,
            startsInHours is { } hours ? now.AddHours(hours) : null, now));
    }

    [Fact]
    public void TheSummarySaysNothingAboutWhatCame()
    {
        Assert.NotEqual(AlertTexts.Summary(AlertLanguage.English), AlertTexts.Summary(AlertLanguage.Nepali));
        Assert.Throws<ArgumentOutOfRangeException>(() => AlertTexts.Summary((AlertLanguage)99));
    }
}
