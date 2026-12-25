namespace WeCan.Application.Features.Now.CancelNowInvitation;

/// <summary>The outcome of taking back an invitation. Contains no HTTP types.</summary>
public abstract record CancelNowInvitationResult
{
    private CancelNowInvitationResult() { }

    /// <summary>The invitation is cancelled, now or already.</summary>
    public sealed record Cancelled : CancelNowInvitationResult;

    /// <summary>The invitation does not wait any more. Nothing changed.</summary>
    public sealed record Closed : CancelNowInvitationResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record SessionEnded : CancelNowInvitationResult;

    /// <summary>The caller has no such invitation, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : CancelNowInvitationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : CancelNowInvitationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : CancelNowInvitationResult;
}
