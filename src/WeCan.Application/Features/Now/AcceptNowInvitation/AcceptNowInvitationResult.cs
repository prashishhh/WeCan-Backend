namespace WeCan.Application.Features.Now.AcceptNowInvitation;

/// <summary>The outcome of accepting an invitation. Contains no HTTP types.</summary>
public abstract record AcceptNowInvitationResult
{
    private AcceptNowInvitationResult() { }

    /// <summary>The invitation is accepted, now or already. Holds the chat of the two people.</summary>
    public sealed record Accepted(Guid ConversationId) : AcceptNowInvitationResult;

    /// <summary>The invitation does not wait any more. Nothing changed.</summary>
    public sealed record Closed : AcceptNowInvitationResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record SessionEnded : AcceptNowInvitationResult;

    /// <summary>The session is paused, so nothing can be accepted. Nothing changed.</summary>
    public sealed record SessionPaused : AcceptNowInvitationResult;

    /// <summary>Another invitation is accepted. Nothing changed.</summary>
    public sealed record SessionMatched : AcceptNowInvitationResult;

    /// <summary>The caller has no such invitation, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : AcceptNowInvitationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : AcceptNowInvitationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : AcceptNowInvitationResult;
}
