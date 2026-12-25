namespace WeCan.Application.Features.Activities.Activities;

/// <summary>The stable codes of what the state of an activity does not allow.</summary>
public static class ActivityConflicts
{
    /// <summary>The host is not in the community that the draft names, or that one is not active.</summary>
    public const string NotInCommunity = "not_in_community";

    /// <summary>Every seat is taken.</summary>
    public const string Full = "activity_full";

    /// <summary>It has started, so nobody joins and nothing about it changes.</summary>
    public const string AlreadyStarted = "already_started";

    /// <summary>It is over or cancelled.</summary>
    public const string Closed = "activity_closed";

    /// <summary>It is still a draft.</summary>
    public const string NotPublished = "not_published";

    /// <summary>The group cannot be smaller than the number of people in it.</summary>
    public const string CapacityBelowMembers = "capacity_below_members";

    /// <summary>The request or invitation does not wait any more, or the person may not ask again.</summary>
    public const string RequestClosed = "request_closed";

    /// <summary>The person asked already, and the host can accept that.</summary>
    public const string RequestWaiting = "request_already_waiting";

    /// <summary>The person takes part already.</summary>
    public const string AlreadyMember = "already_member";

    /// <summary>The person was invited before.</summary>
    public const string AlreadyInvited = "already_invited";

    /// <summary>A host cancels an activity and cannot leave it.</summary>
    public const string HostCannotLeave = "host_cannot_leave";

    /// <summary>The place that the draft names left the list.</summary>
    public const string PlaceNotListed = "place_not_listed";
}
