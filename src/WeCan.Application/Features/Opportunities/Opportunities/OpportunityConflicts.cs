namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>The stable codes of what the state of a listing or of an application does not allow.</summary>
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

    /// <summary>The person applied before and was declined, or withdrew too often.</summary>
    public const string AlreadyApplied = "already_applied";

    /// <summary>The application does not wait any more.</summary>
    public const string ApplicationClosed = "application_closed";

    /// <summary>The applicant has to appear to others first.</summary>
    public const string ProfileHidden = "profile_hidden";
}
