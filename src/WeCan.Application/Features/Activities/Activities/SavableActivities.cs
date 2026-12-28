using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>Lets people save activities. One they may not see any more shows nothing in their list.</summary>
public sealed class SavableActivities(IActivities activities, TimeProvider clock) : ISavableItems
{
    /// <inheritdoc />
    public SavedItemType Type => SavedItemType.Activity;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken) =>
        (await activities.FindAsync(viewerId, itemIds, clock.GetUtcNow(), cancellationToken))
            .ToDictionary(card => card.Id, card => new ItemCard(card.Title, card.Area.Name, card.StartsAt,
                Category: card.Category, Host: card.Host));
}
