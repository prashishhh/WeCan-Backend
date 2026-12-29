using WeCan.Api.Features.Media;
using WeCan.Api.Features.Plans;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Events.Events;

namespace WeCan.Api.Features.Events;

/// <summary>What a list shows about an event.</summary>
/// <param name="EventId">Its identifier.</param>
/// <param name="Title">Its title.</param>
/// <param name="Category">What it is about.</param>
/// <param name="Area">The city or municipality.</param>
/// <param name="StartsAt">The start, in UTC.</param>
/// <param name="EndsAt">The end, in UTC.</param>
/// <param name="TimeZone">The time zone to show both in, such as Asia/Kathmandu.</param>
/// <param name="Organizer">Who organizes it.</param>
/// <param name="IsOnline">Whether people can take part through a link.</param>
/// <param name="Capacity">How many people can register.</param>
/// <param name="Registered">How many did. It is full when this equals capacity.</param>
/// <param name="RegistrationEndsAt">Until when people register, in UTC.</param>
/// <param name="Visibility">public or community.</param>
/// <param name="Status">draft, waiting_for_check, published, completed or cancelled.</param>
/// <param name="Mine">The caller's part in it: organizer or registered. Null without any.</param>
/// <param name="CanRegister">
/// Whether registering would give the caller a seat now. False when it is full or registration is closed for the caller. An
/// unfinished setup is not part of it.
/// </param>
/// <param name="Community">The community it belongs to. Null without one, and when the caller may not see that one.</param>
/// <param name="Cover">Where to open the cover, or null without one that staff approved.</param>
public sealed record EventCardResponse(Guid EventId, string Title, ChoiceResponse Category, AreaResponse Area,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string TimeZone, GroupPersonResponse Organizer, bool IsOnline,
    int Capacity, int Registered, DateTimeOffset RegistrationEndsAt, string Visibility, string Status, string? Mine, bool CanRegister,
    PlanCommunityResponse? Community, PhotoLinksResponse? Cover)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static EventCardResponse From(EventCard card) => new(card.Id, card.Title,
        new ChoiceResponse(card.Category.Code, card.Category.Name, card.Category.NameNe), AreaResponse.From(card.Area),
        card.StartsAt, card.EndsAt, card.TimeZone, GroupPersonResponse.From(card.Organizer), card.IsOnline,
        card.Capacity, card.Registered, card.RegistrationEndsAt, card.VisibilityCode, card.StateCode, card.MineCode, card.CanRegister,
        card.Community is { } community ? new PlanCommunityResponse(community.Id, community.Name) : null,
        card.Cover is { } cover ? PhotoLinksResponse.From(cover) : null);
}
