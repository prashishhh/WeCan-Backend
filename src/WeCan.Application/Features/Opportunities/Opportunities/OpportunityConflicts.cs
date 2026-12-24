namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>The stable codes of what the state of a listing does not allow.</summary>
public static class OpportunityConflicts
{
    /// <summary>It is closed or expired.</summary>
    public const string Closed = "listing_closed";

    /// <summary>Staff look at it, so nothing in it changes.</summary>
    public const string WaitingForCheck = "waiting_for_check";

    /// <summary>The time at which the draft was to close has passed.</summary>
    public const string DeadlinePassed = "deadline_passed";

    /// <summary>The publisher is not in the community that the draft names, or that one is not active.</summary>
    public const string NotInCommunity = "not_in_community";
}
