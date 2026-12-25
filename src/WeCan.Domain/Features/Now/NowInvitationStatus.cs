namespace WeCan.Domain.Features.Now;

/// <summary>The state of an invitation. Values match <c>now_invitations.status</c> and are never renumbered.</summary>
public enum NowInvitationStatus
{
    /// <summary>Waiting for an answer.</summary>
    Pending = 1,

    /// <summary>Accepted. A session has one of these at a time.</summary>
    Accepted = 2,

    /// <summary>Declined by the publisher. The sender is not told.</summary>
    Declined = 3,

    /// <summary>Taken back by the sender, or ended by a block.</summary>
    Cancelled = 4,

    /// <summary>Not answered before the session closed.</summary>
    Expired = 5,

    /// <summary>Accepted once, and then the publisher showed the session again.</summary>
    Released = 6
}
