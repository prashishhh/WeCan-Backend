using WeCan.Api.Features.Plans;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Opportunities.Opportunities;

namespace WeCan.Api.Features.Opportunities;

/// <summary>What a list shows about an opportunity.</summary>
/// <param name="OpportunityId">Its identifier.</param>
/// <param name="Title">Its title.</param>
/// <param name="Category">What kind it is.</param>
/// <param name="Skills">What it looks for, by English name. Empty when it names none.</param>
/// <param name="WorkArrangement">in_person, remote or both.</param>
/// <param name="Area">The city or municipality. Null for remote work without one.</param>
/// <param name="Publisher">Whose listing it is.</param>
/// <param name="PublishedAt">When it first went public, in UTC. Null before that.</param>
/// <param name="ClosesAt">When it closes by itself, in UTC. Null for a draft without a deadline.</param>
/// <param name="Status">draft, waiting_for_check, published, closed or expired.</param>
/// <param name="IsMine">Whether the caller published it.</param>
/// <param name="Community">The community it belongs to. Null without one, and when the caller may not see that one.</param>
public sealed record OpportunityCardResponse(Guid OpportunityId, string Title, ChoiceResponse Category,
    IReadOnlyList<ChoiceResponse> Skills, string WorkArrangement, AreaResponse? Area, GroupPersonResponse Publisher,
    DateTimeOffset? PublishedAt, DateTimeOffset? ClosesAt, string Status, bool IsMine, PlanCommunityResponse? Community)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static OpportunityCardResponse From(OpportunityCard card) => new(card.Id, card.Title,
        new ChoiceResponse(card.Category.Code, card.Category.Name, card.Category.NameNe),
        [.. card.Skills.Select(skill => new ChoiceResponse(skill.Code, skill.Name, skill.NameNe))],
        card.ArrangementCode, card.Area is { } area ? AreaResponse.From(area) : null,
        GroupPersonResponse.From(card.Publisher), card.PublishedAt, card.ClosesAt, card.StateCode, card.IsPublisher,
        card.Community is { } community ? new PlanCommunityResponse(community.Id, community.Name) : null);
}
