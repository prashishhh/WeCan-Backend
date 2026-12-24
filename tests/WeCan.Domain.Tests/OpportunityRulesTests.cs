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
    public void ItsNotificationsHaveStableCodes(NotificationKind kind, string code) =>
        Assert.Equal(code, NotificationRules.Code(kind));
}
