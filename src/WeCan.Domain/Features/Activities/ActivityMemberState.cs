namespace WeCan.Domain.Features.Activities;

/// <summary>How a person stands to an activity. Values match <c>activity_members.state</c> and are never renumbered.</summary>
public enum ActivityMemberState
{
    /// <summary>Asked to join and waits for the host. Holds no seat.</summary>
    Pending = 1,

    /// <summary>Takes part and holds a seat.</summary>
    Accepted = 2,

    /// <summary>The host refused the request.</summary>
    Declined = 3,

    /// <summary>The person took back a request, refused an invitation or left.</summary>
    Withdrawn = 4,

    /// <summary>The host removed the person, or took back an invitation.</summary>
    Removed = 5,

    /// <summary>The host invited the person, who has not answered. Holds no seat.</summary>
    Invited = 6
}
