using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>What a list shows about an opportunity.</summary>
/// <param name="Id">The listing.</param>
/// <param name="Title">Its title.</param>
/// <param name="Category">What kind it is.</param>
/// <param name="Skills">What it looks for, by English name.</param>
/// <param name="Arrangement">Where people work together.</param>
/// <param name="Area">The city or municipality, or null for one that names none.</param>
/// <param name="Publisher">Whose listing it is.</param>
/// <param name="PublishedAt">When it first went public, in UTC, or null before that.</param>
/// <param name="ClosesAt">When it closes by itself, in UTC, or null for a draft without a deadline.</param>
/// <param name="State">Its stored state.</param>
/// <param name="IsPublisher">Whether it is the viewer's own.</param>
/// <param name="Community">The community it belongs to, when the viewer sees that one, or null.</param>
public sealed record OpportunityCard(Guid Id, string Title, Choice Category, IReadOnlyList<Choice> Skills,
    WorkArrangement Arrangement, AreaChoice? Area, GroupPerson Publisher, DateTimeOffset? PublishedAt,
    DateTimeOffset? ClosesAt, OpportunityState State, bool IsPublisher, PlanCommunity? Community)
{
    /// <summary>The stable code of the arrangement.</summary>
    public string ArrangementCode => OpportunityCodes.Code(Arrangement);

    /// <summary>The stable code of the state.</summary>
    public string StateCode => OpportunityCodes.Code(State);
}

/// <summary>A listing as one viewer may see it.</summary>
/// <param name="Card">What a list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="Deadline">The deadline that the publisher chose, in UTC, or null without one.</param>
/// <param name="Refusal">What staff wrote when they refused it or its last change, for the publisher only, otherwise null.</param>
/// <param name="Change">A change that waits for staff, for the publisher only, otherwise null.</param>
/// <param name="Application">The viewer's own application, or null when they never applied.</param>
public sealed record OpportunityDetails(OpportunityCard Card, string Description, DateTimeOffset? Deadline,
    string? Refusal, OpportunityChange? Change, OwnApplication? Application)
{
    /// <summary>Whether the viewer saved it. Only the viewer is told.</summary>
    public bool IsSaved { get; init; }

    /// <summary>How many applications wait for an answer, for the publisher only, otherwise null.</summary>
    public int? Waiting { get; init; }
}
