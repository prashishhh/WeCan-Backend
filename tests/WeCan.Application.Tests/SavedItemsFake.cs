using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Tests;

/// <summary>Saved items in which everything that is asked for was saved, and which note what was asked.</summary>
internal sealed class SavedItemsFake : ISavedItems
{
    public List<(SavedItemType Type, Guid ItemId)> Asked { get; } = [];

    public Task<bool> HasAsync(Guid userId, SavedItemType type, Guid itemId, CancellationToken cancellationToken)
    {
        Asked.Add((type, itemId));
        return Task.FromResult(true);
    }

    public Task<SavedItemChange> SaveAsync(Guid userId, SavedItemType type, Guid itemId, DateTimeOffset now,
        CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<SavedItemChange> RemoveAsync(Guid userId, SavedItemType type, Guid itemId,
        CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Page<SavedItem>?> ListAsync(Guid userId, IReadOnlyCollection<SavedItemType> types, PageRequest page,
        CancellationToken cancellationToken) => throw new NotSupportedException();
}
