using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Places.Places;

/// <summary>Lets people save places. One that is not listed any more shows nothing in their list.</summary>
public sealed class SavablePlaces(IPlaces places) : ISavableItems
{
    /// <inheritdoc />
    public SavedItemType Type => SavedItemType.Place;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken) =>
        (await places.FindAsync(viewerId, itemIds, cancellationToken))
            .ToDictionary(card => card.Id, card => new ItemCard(card.Name, card.Area.Name, Cover: card.Cover,
                Category: card.Category));
}
