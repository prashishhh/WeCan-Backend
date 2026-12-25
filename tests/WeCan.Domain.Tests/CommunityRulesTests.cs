using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class CommunityRulesTests
{
    [Fact]
    public void EveryValueHasItsOwnCode()
    {
        foreach (var scope in Enum.GetValues<CommunityScope>())
        {
            Assert.Equal(scope, CommunityCodes.ParseScope(CommunityCodes.Code(scope)));
        }

        foreach (var visibility in Enum.GetValues<CommunityVisibility>())
        {
            Assert.Equal(visibility, CommunityCodes.ParseVisibility(CommunityCodes.Code(visibility)));
        }

        foreach (var joining in Enum.GetValues<CommunityJoining>())
        {
            Assert.Equal(joining, CommunityCodes.ParseJoining(CommunityCodes.Code(joining)));
        }

        Assert.Null(CommunityCodes.ParseScope("Local"));
        Assert.Null(CommunityCodes.ParseVisibility(null));
        Assert.Null(CommunityCodes.ParseJoining(""));
        Assert.Equal(["draft", "waiting_for_check", "active", "read_only", "closed"],
            Enum.GetValues<CommunityState>().Select(CommunityCodes.Code));
        Assert.Equal(["pending", "accepted", "declined", "left", "removed", "banned", "invited"],
            Enum.GetValues<CommunityMemberState>().Select(CommunityCodes.Code));
        Assert.Equal(ReportTarget.Community, ReportCodes.ParseTarget(ReportCodes.Code(ReportTarget.Community)));
        Assert.Equal(ReportTarget.CommunityPost, ReportCodes.ParseTarget(ReportCodes.Code(ReportTarget.CommunityPost)));
        Assert.Equal(ReportTarget.CommunityReply, ReportCodes.ParseTarget(ReportCodes.Code(ReportTarget.CommunityReply)));
        Assert.False(ReportRules.Fits(ReportTarget.Community, ReportReason.IncorrectPlaceData));
    }

    // A community is handed over, so it never has two owners or none by a change of roles.
    [Fact]
    public void EveryRoleExceptOwnerCanBeGiven()
    {
        foreach (var role in Enum.GetValues<CommunityRole>())
        {
            Assert.Equal(role is CommunityRole.Owner ? null : role,
                CommunityCodes.ParseGivenRole(CommunityCodes.Code(role)));
        }
    }

    // Nobody lists who left or was declined.
    [Fact]
    public void FourStatesOfMembersAreListed() => Assert.Equal(
        [CommunityMemberState.Pending, CommunityMemberState.Accepted, CommunityMemberState.Banned,
            CommunityMemberState.Invited],
        Enum.GetValues<CommunityMemberState>().Where(state =>
            CommunityCodes.ParseListed(CommunityCodes.Code(state)) is not null));

    [Theory]
    [InlineData(CommunityRole.Owner, CommunityRole.Admin, true)]
    [InlineData(CommunityRole.Owner, CommunityRole.Owner, false)]
    [InlineData(CommunityRole.Admin, CommunityRole.Moderator, true)]
    [InlineData(CommunityRole.Admin, CommunityRole.Admin, false)]
    [InlineData(CommunityRole.Admin, CommunityRole.Owner, false)]
    [InlineData(CommunityRole.Moderator, CommunityRole.Member, false)]
    [InlineData(CommunityRole.Member, CommunityRole.Member, false)]
    public void NobodyRemovesSomebodyAtOrAboveTheirRole(CommunityRole by, CommunityRole other, bool expected) =>
        Assert.Equal(expected, CommunityRules.MayRemove(by, other));
}
