using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.Events;

/// <summary>Lets people save events. One they may not see any more shows nothing in their list.</summary>
public sealed class SavableEvents(IEvents events, TimeProvider clock) : ISavableItems
{
    /// <inheritdoc />
    public SavedItemType Type => SavedItemType.Event;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken) =>
        (await events.FindAsync(viewerId, itemIds, clock.GetUtcNow(), cancellationToken))
            .ToDictionary(card => card.Id, card => new ItemCard(card.Title, card.Area.Name, card.StartsAt, card.Cover,
                card.Category));
}
