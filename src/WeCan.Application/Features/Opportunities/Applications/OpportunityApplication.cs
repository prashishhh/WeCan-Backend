using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.Applications;

/// <summary>An application, as the publisher of the listing reads it.</summary>
/// <param name="Id">The application.</param>
/// <param name="Person">Who applied.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Introduction">The applicant's words, or null after staff removed them.</param>
/// <param name="ConversationId">The chat of the two people once it is accepted, otherwise null.</param>
/// <param name="AppliedAt">When it was sent, in UTC.</param>
public sealed record OpportunityApplication(Guid Id, GroupPerson Person, ApplicationState State, string? Introduction,
    Guid? ConversationId, DateTimeOffset AppliedAt)
{
    /// <summary>The stable code of the state.</summary>
    public string StateCode => OpportunityCodes.Code(State);
}

/// <summary>What an applicant knows about their own application.</summary>
/// <param name="Id">The application.</param>
/// <param name="State">Where it stands.</param>
/// <param name="ConversationId">The chat with the publisher once it is accepted, otherwise null.</param>
/// <param name="Introduction">What they wrote, or null after staff removed it.</param>
/// <param name="AppliedAt">When they last sent it, in UTC.</param>
public sealed record OwnApplication(Guid Id, ApplicationState State, Guid? ConversationId, string? Introduction,
    DateTimeOffset AppliedAt)
{
    /// <summary>The stable code of the state.</summary>
    public string StateCode => OpportunityCodes.Code(State);
}
