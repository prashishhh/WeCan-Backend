using WeCan.Api.Features.Plans;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Activities.Activities;

namespace WeCan.Api.Features.Activities;

/// <summary>What a list shows about an activity.</summary>
/// <param name="ActivityId">Its identifier.</param>
/// <param name="Title">Its title.</param>
/// <param name="Category">What people do.</param>
/// <param name="Area">The city or municipality.</param>
/// <param name="StartsAt">The start, in UTC.</param>
/// <param name="EndsAt">The end, in UTC.</param>
/// <param name="TimeZone">The time zone to show both in, such as Asia/Kathmandu.</param>
/// <param name="Host">Who hosts it.</param>
/// <param name="Capacity">The size of the group with the host.</param>
/// <param name="Going">How many seats are taken, with the host. It is full when this equals capacity.</param>
/// <param name="Joining">open, or approval when the host accepts each person.</param>
/// <param name="Visibility">public, invite_only or community.</param>
/// <param name="Status">draft, published, completed or cancelled.</param>
/// <param name="Mine">
/// The caller's part in it: host, pending, accepted, declined, withdrawn, removed or invited. Null without any.
/// </param>
/// <param name="CanJoin">
/// Whether joining would give the caller a seat or a new request now. False when it is full, has started or cannot be asked
/// for any more. An unfinished setup is not part of it.
/// </param>
/// <param name="Community">The community it belongs to. Null without one, and when the caller may not see that one.</param>
public sealed record ActivityCardResponse(Guid ActivityId, string Title, ChoiceResponse Category, AreaResponse Area,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string TimeZone, GroupPersonResponse Host, int Capacity, int Going,
    string Joining, string Visibility, string Status, string? Mine, bool CanJoin,
    PlanCommunityResponse? Community)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static ActivityCardResponse From(ActivityCard card) => new(card.Id, card.Title,
        new ChoiceResponse(card.Category.Code, card.Category.Name, card.Category.NameNe), AreaResponse.From(card.Area),
        card.StartsAt, card.EndsAt, card.TimeZone, GroupPersonResponse.From(card.Host), card.Capacity, card.Going,
        card.JoiningCode, card.VisibilityCode, card.StateCode, card.MineCode, card.CanJoin,
        card.Community is { } community ? new PlanCommunityResponse(community.Id, community.Name) : null);
}
