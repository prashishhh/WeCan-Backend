namespace WeCan.Domain.Features.Safety;

/// <summary>
/// The kinds of things that can be reported. Values match <c>reports.target_type</c> and are never renumbered. Each
/// feature adds its own kind when it is built.
/// </summary>
public enum ReportTarget
{
    /// <summary>A person's Discovery profile, named by the account.</summary>
    Profile = 1,

    /// <summary>A connection request, by the person who received it.</summary>
    ConnectionRequest = 2,

    /// <summary>A chat message, by another member of the chat.</summary>
    Message = 3,

    /// <summary>One approved photo of a profile.</summary>
    Photo = 4,

    /// <summary>A WE CAN NOW session, for its note.</summary>
    NowSession = 5,

    /// <summary>A WE CAN NOW invitation, by the publisher who received it.</summary>
    NowInvitation = 6,

    /// <summary>An activity, by anyone but its host.</summary>
    Activity = 7,

    /// <summary>A community that was open, by anyone but its owner.</summary>
    Community = 8,

    /// <summary>A post in a community, by anyone who can read it but its author.</summary>
    CommunityPost = 9,

    /// <summary>A reply to a post in a community, by anyone who can read it but its author.</summary>
    CommunityReply = 10,

    /// <summary>An event that was published, by anyone but its organizer.</summary>
    Event = 11,

    /// <summary>A listed place, by anyone. It belongs to nobody, so the report is about no person.</summary>
    Place = 12,

    /// <summary>A listing that was published, by anyone but its publisher.</summary>
    Opportunity = 13,

    /// <summary>An application, by the publisher who received it.</summary>
    OpportunityApplication = 14
}
