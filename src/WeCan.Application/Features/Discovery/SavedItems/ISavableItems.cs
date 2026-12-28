using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.SavedItems;

/// <summary>
/// The items of one type that can be saved. The feature that owns the type implements it, so saved items never read
/// another feature's tables and always follow that feature's own access rules. Notifications name their subject the same
/// way.
/// </summary>
public interface ISavableItems
{
    /// <summary>The type this feature owns.</summary>
    SavedItemType Type { get; }

    /// <summary>
    /// The cards of those items the viewer may see now. An item that is missing, hidden, private or blocked is left out,
    /// without saying why.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken);
}

/// <summary>The few public facts a list shows about an item of any type.</summary>
/// <param name="Title">Its title or name.</param>
/// <param name="AreaName">The city or municipality, or null when it has none.</param>
/// <param name="StartsAt">When it starts, or null when it has no start.</param>
/// <param name="Cover">Where to open its cover, or null without one.</param>
/// <param name="Category">Its category.</param>
/// <param name="Host">The host of an activity as the viewer may see them, or null for every other type.</param>
public sealed record ItemCard(string Title, string? AreaName = null, DateTimeOffset? StartsAt = null,
    PhotoLinks? Cover = null, Choice? Category = null, GroupPerson? Host = null);
