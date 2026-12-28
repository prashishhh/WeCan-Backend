using WeCan.Application.Features.Now.Invitations;

namespace WeCan.Application.Features.Now.GetNowInvitation;

/// <summary>The outcome of opening one invitation. Contains no HTTP types.</summary>
public abstract record GetNowInvitationResult
{
    private GetNowInvitationResult() { }

    /// <summary>The invitation, as the list shows it.</summary>
    public sealed record Found(NowInvitation Invitation) : GetNowInvitationResult;

    /// <summary>No list of the caller holds it now, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : GetNowInvitationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetNowInvitationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetNowInvitationResult;
}
