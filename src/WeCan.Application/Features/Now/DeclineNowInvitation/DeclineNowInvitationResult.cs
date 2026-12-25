namespace WeCan.Application.Features.Now.DeclineNowInvitation;

/// <summary>The outcome of declining an invitation. Contains no HTTP types.</summary>
public abstract record DeclineNowInvitationResult
{
    private DeclineNowInvitationResult() { }

    /// <summary>The invitation is declined, now or already.</summary>
    public sealed record Declined : DeclineNowInvitationResult;

    /// <summary>The invitation does not wait any more. Nothing changed.</summary>
    public sealed record Closed : DeclineNowInvitationResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record SessionEnded : DeclineNowInvitationResult;

    /// <summary>The caller has no such invitation, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : DeclineNowInvitationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : DeclineNowInvitationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : DeclineNowInvitationResult;
}
