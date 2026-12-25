using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class ActivityRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EveryValueHasItsOwnCode()
    {
        foreach (var joining in Enum.GetValues<ActivityJoining>())
        {
            Assert.Equal(joining, ActivityCodes.ParseJoining(ActivityCodes.Code(joining)));
        }

        foreach (var visibility in Enum.GetValues<ActivityVisibility>())
        {
            Assert.Equal(visibility, ActivityCodes.ParseVisibility(ActivityCodes.Code(visibility)));
        }

        Assert.Null(ActivityCodes.ParseJoining("Open"));
        Assert.Null(ActivityCodes.ParseVisibility(null));
        Assert.Null(ActivityCodes.ParsePlaceShownTo("Everyone"));
        Assert.Equal(["draft", "published", "completed", "cancelled"],
            Enum.GetValues<ActivityState>().Select(ActivityCodes.Code));
        Assert.Equal(["pending", "accepted", "declined", "withdrawn", "removed", "invited"],
            Enum.GetValues<ActivityMemberState>().Select(ActivityCodes.Code));
        Assert.Equal(ReportTarget.Activity, ReportCodes.ParseTarget(ReportCodes.Code(ReportTarget.Activity)));
        Assert.False(ReportRules.Fits(ReportTarget.Activity, ReportReason.IncorrectPlaceData));
        Assert.Equal(Enum.GetValues<NotificationKind>().Length,
            Enum.GetValues<NotificationKind>().Select(NotificationRules.Code).Distinct().Count());
    }

    // The host never lists who left or was refused.
    [Fact]
    public void OnlyThreeStatesOfMembersAreListed() => Assert.Equal(
        [ActivityMemberState.Pending, ActivityMemberState.Accepted, ActivityMemberState.Invited],
        Enum.GetValues<ActivityMemberState>().Where(state =>
            ActivityCodes.ParseListed(ActivityCodes.Code(state)) is not null));

    [Theory]
    [InlineData(1, 60, true)]
    [InlineData(0, 60, false)]
    [InlineData(-1, 60, false)]
    [InlineData(90 * 24 * 60, 60, true)]
    [InlineData(90 * 24 * 60 + 1, 60, false)]
    [InlineData(60, 0, false)]
    [InlineData(60, 7 * 24 * 60, true)]
    [InlineData(60, 7 * 24 * 60 + 1, false)]
    public void APlanLiesAheadAndEndsAfterItsStart(int startsIn, int minutes, bool expected)
    {
        var start = Now.AddMinutes(startsIn);
        Assert.Equal(expected, PlanTime.TryCreate(start, start.AddMinutes(minutes), "Asia/Kathmandu",
            ActivityRules.FarthestStart, ActivityRules.LongestDuration, Now) is not null);
    }

    [Theory]
    [InlineData(180 * 24 * 60, 14 * 24 * 60, true)]
    [InlineData(180 * 24 * 60 + 1, 60, false)]
    [InlineData(60, 14 * 24 * 60 + 1, false)]
    public void AnEventLiesFartherAheadAndLastsLonger(int startsIn, int minutes, bool expected)
    {
        var start = Now.AddMinutes(startsIn);
        Assert.Equal(expected, PlanTime.TryCreate(start, start.AddMinutes(minutes), "Asia/Kathmandu",
            EventRules.FarthestStart, EventRules.LongestDuration, Now) is not null);
    }

    [Theory]
    [InlineData("Asia/Kathmandu", true)]
    [InlineData("Europe/London", true)]
    [InlineData("asia/kathmandu", false)]
    [InlineData("Nepal Standard Time", false)]
    [InlineData("+05:45", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ATimeZoneIsNamedAsInTheIanaList(string? zone, bool expected) => Assert.Equal(expected,
        PlanTime.TryCreate(Now.AddDays(1), Now.AddDays(2), zone, ActivityRules.FarthestStart,
            ActivityRules.LongestDuration, Now) is not null);

    [Fact]
    public void TimesAreKeptInUtc()
    {
        var start = new DateTimeOffset(2027, 1, 2, 6, 0, 0, new TimeSpan(5, 45, 0));
        var time = PlanTime.TryCreate(start, start.AddHours(1), "Asia/Kathmandu", ActivityRules.FarthestStart,
            ActivityRules.LongestDuration, Now)!;
        Assert.Equal(TimeSpan.Zero, time.StartsAt.Offset);
        Assert.Equal(start, time.StartsAt);
        Assert.Equal(TimeSpan.Zero, time.EndsAt.Offset);
    }

    [Fact]
    public void AReminderComesADayOrTwoHoursBeforeOrNotAtAll()
    {
        Assert.Equal(Now.AddDays(1), PlanTime.ReminderAt(Now.AddDays(2), Now));
        Assert.Equal(Now.AddHours(22), PlanTime.ReminderAt(Now.AddDays(1), Now));
        Assert.Null(PlanTime.ReminderAt(Now.AddHours(2), Now));
    }
}
