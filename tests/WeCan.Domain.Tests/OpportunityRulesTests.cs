using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class OpportunityRulesTests
{
    [Fact]
    public void EveryValueHasItsOwnCode()
    {
        foreach (var arrangement in Enum.GetValues<WorkArrangement>())
        {
            Assert.Equal(arrangement, OpportunityCodes.ParseArrangement(OpportunityCodes.Code(arrangement)));
        }

        Assert.Null(OpportunityCodes.ParseArrangement("Remote"));
        Assert.Null(OpportunityCodes.ParseArrangement(null));
        Assert.Equal(["draft", "waiting_for_check", "published", "closed", "expired"],
            Enum.GetValues<OpportunityState>().Select(OpportunityCodes.Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => OpportunityCodes.Code((OpportunityState)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => OpportunityCodes.Code((WorkArrangement)9));
    }

    [Fact]
    public void AListingCanBeReportedForEverythingButPlaceData()
    {
        Assert.Equal(ReportTarget.Opportunity, ReportCodes.ParseTarget(ReportCodes.Code(ReportTarget.Opportunity)));
        Assert.True(ReportRules.Fits(ReportTarget.Opportunity, ReportReason.Scam));
        Assert.False(ReportRules.Fits(ReportTarget.Opportunity, ReportReason.IncorrectPlaceData));
    }

    [Theory]
    [InlineData(NotificationKind.OpportunityApproved, "opportunity_approved")]
    [InlineData(NotificationKind.OpportunityRefused, "opportunity_refused")]
    [InlineData(NotificationKind.OpportunityCheckExpired, "opportunity_check_expired")]
    [InlineData(NotificationKind.OpportunityClosing, "opportunity_closing")]
    [InlineData(NotificationKind.ApplicationReceived, "application_received")]
    [InlineData(NotificationKind.ApplicationAccepted, "application_accepted")]
    [InlineData(NotificationKind.ApplicationDeclined, "application_declined")]
    public void ItsNotificationsHaveStableCodes(NotificationKind kind, string code) =>
        Assert.Equal(code, NotificationRules.Code(kind));

    [Theory]
    [InlineData(null, ApplicationState.Pending)]
    [InlineData("pending", ApplicationState.Pending)]
    [InlineData("accepted", ApplicationState.Accepted)]
    [InlineData("declined", ApplicationState.Declined)]
    [InlineData("withdrawn", null)]
    [InlineData("Pending", null)]
    public void APublisherListsWhatIsNotWithdrawn(string? code, ApplicationState? state) =>
        Assert.Equal(state, OpportunityCodes.ParseListed(code));

    [Fact]
    public void ApplicationsHaveStableCodes()
    {
        Assert.Equal(["pending", "accepted", "declined", "withdrawn"],
            Enum.GetValues<ApplicationState>().Select(OpportunityCodes.Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => OpportunityCodes.Code((ApplicationState)0));
        Assert.Equal(ReportTarget.OpportunityApplication, ReportCodes.ParseTarget("opportunity_application"));
        Assert.Equal("opportunity_application", ReportCodes.Code(ReportTarget.OpportunityApplication));
        Assert.True(ReportRules.Fits(ReportTarget.OpportunityApplication, ReportReason.Scam));
        Assert.False(ReportRules.Fits(ReportTarget.OpportunityApplication, ReportReason.IncorrectPlaceData));
    }
}
