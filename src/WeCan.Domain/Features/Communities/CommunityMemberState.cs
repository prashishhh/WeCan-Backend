namespace WeCan.Domain.Features.Communities;

/// <summary>How a person stands to a community. Values match <c>community_members.state</c> and are never renumbered.</summary>
public enum CommunityMemberState
{
    /// <summary>Waits for the answer to a request.</summary>
    Pending = 1,

    /// <summary>A member.</summary>
    Accepted = 2,

    /// <summary>The request was refused.</summary>
    Declined = 3,

    /// <summary>Left, took a request back or refused an invitation.</summary>
    Left = 4,

    /// <summary>Taken out. The person may ask again.</summary>
    Removed = 5,

    /// <summary>Taken out for good, until somebody invites them.</summary>
    Banned = 6,

    /// <summary>Has not answered an invitation yet.</summary>
    Invited = 7
}
