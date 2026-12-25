namespace WeCan.Application.Features.Communities.Communities;

/// <summary>The stable codes of what the state of a community does not allow.</summary>
public static class CommunityConflicts
{
    /// <summary>It is still a draft, or waits for staff.</summary>
    public const string NotOpen = "not_open";

    /// <summary>Staff are looking at it, so its text does not change.</summary>
    public const string WaitingForCheck = "waiting_for_check";

    /// <summary>It has no owner, so nothing changes until staff name one.</summary>
    public const string ReadOnly = "read_only";

    /// <summary>It is closed.</summary>
    public const string Closed = "community_closed";

    /// <summary>The request or membership is over, or the person may not ask yet.</summary>
    public const string RequestClosed = "request_closed";

    /// <summary>The person asked already, and an admin can accept that.</summary>
    public const string RequestWaiting = "request_already_waiting";

    /// <summary>The person is a member already.</summary>
    public const string AlreadyMember = "already_member";

    /// <summary>The person refused an invitation not long ago.</summary>
    public const string AlreadyInvited = "already_invited";

    /// <summary>The post was deleted, so nobody replies to it any more.</summary>
    public const string PostDeleted = "post_deleted";

    /// <summary>An owner hands the community over before they leave its other members.</summary>
    public const string OwnerMustTransfer = "owner_must_transfer";
}
