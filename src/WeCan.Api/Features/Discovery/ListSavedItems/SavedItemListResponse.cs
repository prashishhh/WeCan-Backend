using WeCan.Api.Features.Media;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Discovery.ListSavedItems;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Discovery.ListSavedItems;

/// <summary>One page of the caller's saved items.</summary>
/// <param name="Items">The last saved first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record SavedItemListResponse(IReadOnlyList<SavedItemResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static SavedItemListResponse From(Page<SavedItemView> page) => new(
        [.. page.Items.Select(item => new SavedItemResponse(item.Type, item.ItemId, item.SavedAt, item.Card is not null,
            item.Card?.Title, item.Card?.AreaName, item.Card?.StartsAt,
            item.Card?.Cover is { } cover ? PhotoLinksResponse.From(cover) : null,
            item.Card?.Category is { } category
                ? new ChoiceResponse(category.Code, category.Name, category.NameNe)
                : null,
            item.Card?.Host is { } host ? GroupPersonResponse.From(host) : null))],
        page.Next?.Encode());
}

/// <summary>One saved item.</summary>
/// <param name="Type">activity, community, event, place or opportunity.</param>
/// <param name="Id">The identifier of the item.</param>
/// <param name="SavedAt">When the caller saved it, in UTC.</param>
/// <param name="Available">False when the caller can no longer see it. The rest is then null, and no reason is given.</param>
/// <param name="Title">Its title or name.</param>
/// <param name="AreaName">Its city or municipality, when it has one.</param>
/// <param name="StartsAt">When it starts, in UTC, when it has a start.</param>
/// <param name="Cover">Where to open the cover of an event, community or place, or null without one.</param>
/// <param name="Category">Its category, in the form of its card.</param>
/// <param name="Host">The host of an activity, in the form of its card, or null for every other type.</param>
public sealed record SavedItemResponse(string Type, Guid Id, DateTimeOffset SavedAt, bool Available, string? Title,
    string? AreaName, DateTimeOffset? StartsAt, PhotoLinksResponse? Cover, ChoiceResponse? Category,
    GroupPersonResponse? Host);
