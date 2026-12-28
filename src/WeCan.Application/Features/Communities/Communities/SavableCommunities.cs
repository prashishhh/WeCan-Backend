using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>Lets people save communities. One they may not see any more shows nothing in their list.</summary>
public sealed class SavableCommunities(ICommunities communities) : ISavableItems
{
    /// <inheritdoc />
    public SavedItemType Type => SavedItemType.Community;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken) =>
        (await communities.FindAsync(viewerId, itemIds, cancellationToken))
            .ToDictionary(card => card.Id, card => new ItemCard(card.Name, card.Area?.Name, Cover: card.Cover,
                Category: card.Category));
}
