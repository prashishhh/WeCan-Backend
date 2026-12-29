using WeCan.Api.Features.Media;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Discovery.ListOwnItems;

/// <summary>One page of what the caller takes part in.</summary>
/// <param name="Items">Current activities and events with the soonest first, everything else with the newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record OwnItemListResponse(IReadOnlyList<OwnItemResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static OwnItemListResponse From(Page<OwnItem> page) => new(
        [.. page.Items.Select(item => new OwnItemResponse(item.Id, item.Title,
            item.Area is { } area ? AreaResponse.From(area) : null, item.StartsAt, item.EndsAt, item.TimeZone,
            item.Status, item.Mine, item.Waiting, item.OpportunityId,
            item.Host is { } host ? GroupPersonResponse.From(host) : null,
            item.Organizer is { } organizer ? GroupPersonResponse.From(organizer) : null,
            item.Cover is { } cover ? PhotoLinksResponse.From(cover) : null,
            item.Going, item.Capacity, item.ConversationId, item.Members, item.NewPosts,
            item.Publisher is { } publisher ? GroupPersonResponse.From(publisher) : null,
            item.Category is { } category
                ? new ChoiceResponse(category.Code, category.Name, category.NameNe)
                : null))],
        page.Next?.Encode());
}

/// <summary>Something the caller takes part in.</summary>
/// <param name="Id">Its identifier. For an application it is that of the application.</param>
/// <param name="Title">Its title or name.</param>
/// <param name="Area">The city or municipality, or null when it has none.</param>
/// <param name="StartsAt">When it starts, in UTC, or null when it has no start.</param>
/// <param name="EndsAt">When it ends, or closes by itself, in UTC, or null.</param>
/// <param name="TimeZone">The time zone to show both in, such as Asia/Kathmandu. Null without a start.</param>
/// <param name="Status">Where it stands, with the same codes as in the feature's own list.</param>
/// <param name="Mine">
/// The caller's part: host, organizer, registered, publisher or applicant, the role in a community (owner, admin,
/// moderator or member), or pending, accepted or invited.
/// </param>
/// <param name="Waiting">How many people wait for the caller's answer. Null when that cannot happen.</param>
/// <param name="OpportunityId">For an application, its listing while the caller can open it. Null otherwise.</param>
/// <param name="Host">For an activity, its host as on the card of the activity. Null for any other type.</param>
/// <param name="Organizer">For an event, its organizer as on the card of the event. Null for any other type.</param>
/// <param name="Cover">
/// For an event or community, where to open its approved cover, or null without one. Always null for any other type.
/// </param>
/// <param name="Going">
/// How many seats of an activity, with its host, or of an event are taken, as on its card. Null for any other type.
/// </param>
/// <param name="Capacity">How many seats an activity or event has. Null for any other type.</param>
/// <param name="ConversationId">
/// The group chat of an activity, for its host and accepted members once it is published, or the chat with the publisher
/// once an application is accepted. Null otherwise.
/// </param>
/// <param name="Members">How many members a community has, with the owner, as on its card. Null for any other type.</param>
/// <param name="NewPosts">
/// How many posts of others in a community the caller has not seen, at most 100, as on its card. Null while they are no
/// member, and for any other type.
/// </param>
/// <param name="Publisher">
/// For an application, whose listing it was sent to. Null after a block, once their account closed, and for any other type.
/// </param>
/// <param name="Category">For an opportunity, what kind it is. Null for any other type.</param>
public sealed record OwnItemResponse(Guid Id, string Title, AreaResponse? Area, DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt, string? TimeZone, string Status, string Mine, int? Waiting, Guid? OpportunityId,
    GroupPersonResponse? Host, GroupPersonResponse? Organizer, PhotoLinksResponse? Cover,
    int? Going, int? Capacity, Guid? ConversationId, int? Members, int? NewPosts,
    GroupPersonResponse? Publisher, ChoiceResponse? Category);
