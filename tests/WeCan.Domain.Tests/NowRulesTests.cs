using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class NowRulesTests
{
    [Fact]
    public void ANoteIsCleanedAndHasALimit()
    {
        Assert.Equal("Coffee?\nI pay.", NowNote.TryCreate("  Coffee?\r\nI pay. ")?.Value);
        Assert.NotNull(NowNote.TryCreate(new string('a', NowNote.MaxLength)));
        Assert.Null(NowNote.TryCreate(new string('a', NowNote.MaxLength + 1)));
        Assert.Null(NowNote.TryCreate(" "));
        Assert.Null(NowNote.TryCreate("a\u202Eb"));
    }

    [Theory]
    [InlineData("Coffee at 5?", false)]
    [InlineData("Call 9841234567", true)]
    [InlineData("९८४१२३४५६७", true)]
    [InlineData("asha@example.com", true)]
    [InlineData("see wecan.com", true)]
    public void ContactDetailsAreFoundInANote(string note, bool expected) =>
        Assert.Equal(expected, NowNote.TryCreate(note)!.HasContactDetails());

    [Fact]
    public void EveryValueHasItsOwnCode()
    {
        foreach (var audience in Enum.GetValues<NowAudience>())
        {
            Assert.Equal(audience, NowCodes.ParseAudience(NowCodes.Code(audience)));
        }

        Assert.Null(NowCodes.ParseAudience("Nearby"));
        Assert.Equal(["active", "matched", "paused", "ended", "expired"],
            Enum.GetValues<NowStatus>().Select(NowCodes.Code));
        Assert.Equal(["pending", "accepted", "declined", "cancelled", "expired", "released"],
            Enum.GetValues<NowInvitationStatus>().Select(NowCodes.Code));
        foreach (var target in new[] { ReportTarget.NowSession, ReportTarget.NowInvitation })
        {
            Assert.Equal(target, ReportCodes.ParseTarget(ReportCodes.Code(target)));
            Assert.False(ReportRules.Fits(target, ReportReason.IncorrectPlaceData));
        }

        Assert.Equal(["now_invitation_received", "now_invitation_accepted", "now_ending", "now_plan_cancelled"],
            new[]
                {
                    NotificationKind.NowInvitationReceived, NotificationKind.NowInvitationAccepted,
                    NotificationKind.NowEnding, NotificationKind.NowPlanCancelled
                }
                .Select(NotificationRules.Code));
    }

    // The publisher hears about the end while there is still time to do something about it.
    [Fact]
    public void EverySessionIsLongerThanItsNotice() =>
        Assert.All(NowRules.Lengths, minutes => Assert.True(TimeSpan.FromMinutes(minutes) > NowRules.EndingNotice));
}
