namespace WeCan.Application.Features.Now.SendNowInvitation;

/// <summary>The outcome of inviting. Contains no HTTP types.</summary>
public abstract record SendNowInvitationResult
{
    private SendNowInvitationResult() { }

    /// <summary>The invitation waits for an answer.</summary>
    public sealed record Sent(Guid InvitationId) : SendNowInvitationResult;

    /// <summary>The note breaks the text rules. Nothing changed.</summary>
    public sealed record InvalidNote : SendNowInvitationResult;

    /// <summary>The note holds a banned word. Nothing changed.</summary>
    public sealed record TextNotAllowed : SendNowInvitationResult;

    /// <summary>The caller invited in this session before. Nothing changed.</summary>
    public sealed record AlreadyInvited : SendNowInvitationResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record SessionEnded : SendNowInvitationResult;

    /// <summary>The session takes no invitations at the moment. Nothing changed.</summary>
    public sealed record SessionHidden : SendNowInvitationResult;

    /// <summary>The caller has to finish their setup first. Holds the codes of the empty fields.</summary>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : SendNowInvitationResult;

    /// <summary>The caller has to appear to others first (decision C13). Nothing changed.</summary>
    public sealed record CallerHidden : SendNowInvitationResult;

    /// <summary>The session does not exist for this caller, whatever the reason, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : SendNowInvitationResult;

    /// <summary>The caller sent too many invitations. Holds how long until another one is accepted.</summary>
    public sealed record LimitReached(TimeSpan RetryAfter) : SendNowInvitationResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : SendNowInvitationResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : SendNowInvitationResult;
}
