using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.SavedItems;

/// <summary>What each person saved: only the type and identifier, never a copy of the item.</summary>
public interface ISavedItems
{
    /// <summary>Saves an item. Repeating it changes nothing.</summary>
    Task<SavedItemChange> SaveAsync(Guid userId, SavedItemType type, Guid itemId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Removes a saved item. An item that was not saved stays that way.</summary>
    Task<SavedItemChange> RemoveAsync(Guid userId, SavedItemType type, Guid itemId,
        CancellationToken cancellationToken);

    /// <summary>Whether the person saved this item.</summary>
    Task<bool> HasAsync(Guid userId, SavedItemType type, Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// The person's saved items of the given types, the newest first, or null when the account may not use Discovery.
    /// </summary>
    Task<Page<SavedItem>?> ListAsync(Guid userId, IReadOnlyCollection<SavedItemType> types, PageRequest page,
        CancellationToken cancellationToken);
}

/// <summary>One saved item.</summary>
/// <param name="Id">The identifier of the saved entry, which gives entries saved at the same time a fixed order.</param>
/// <param name="Type">The type of the item.</param>
/// <param name="ItemId">The identifier of the item.</param>
/// <param name="SavedAt">When it was saved.</param>
public sealed record SavedItem(Guid Id, SavedItemType Type, Guid ItemId, DateTimeOffset SavedAt);

/// <summary>The outcome of changing the saved items in the database.</summary>
public enum SavedItemChange
{
    /// <summary>The list now is as wanted, or already was.</summary>
    Done,

    /// <summary>The list is full. Nothing changed.</summary>
    Full,

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    NotEligible
}
