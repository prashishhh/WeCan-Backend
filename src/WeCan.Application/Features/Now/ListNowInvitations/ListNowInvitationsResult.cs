using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Now.ListNowInvitations;

/// <summary>The outcome of listing invitations. Contains no HTTP types.</summary>
public abstract record ListNowInvitationsResult
{
    private ListNowInvitationsResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<NowInvitation> Page) : ListNowInvitationsResult;

    /// <summary>The direction, the cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListNowInvitationsResult;

    /// <summary>WE CAN NOW is switched off.</summary>
    public sealed record NotFound : ListNowInvitationsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListNowInvitationsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListNowInvitationsResult;
}
