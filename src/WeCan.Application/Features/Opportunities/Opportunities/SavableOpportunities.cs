using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>Lets people save listings. One they may not see any more shows nothing in their list.</summary>
public sealed class SavableOpportunities(IOpportunities opportunities, TimeProvider clock) : ISavableItems
{
    /// <inheritdoc />
    public SavedItemType Type => SavedItemType.Opportunity;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken) =>
        (await opportunities.FindAsync(viewerId, itemIds, clock.GetUtcNow(), cancellationToken))
            .ToDictionary(card => card.Id, card => new ItemCard(card.Title, card.Area?.Name,
                Category: card.Category));
}
