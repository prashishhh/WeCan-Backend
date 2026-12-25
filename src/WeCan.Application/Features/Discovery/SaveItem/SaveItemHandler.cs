using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.SaveItem;

/// <summary>Saves an item the caller can see, to find it again later. Its owner is not told.</summary>
public sealed class SaveItemHandler(ICurrentCaller caller, IFeatureSwitches switches,
    IEnumerable<ISavableItems> sources, ISavedItems saved, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="typeCode">The code of the type, as the app sent it.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<SaveItemResult> HandleAsync(string typeCode, Guid itemId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SaveItemResult.Forbidden();
        }

        if (SavedItemRules.Parse(typeCode) is not { } type
            || !(await switches.OnAsync(cancellationToken)).Contains(SavedItemRules.Feature(type))
            || sources.FirstOrDefault(source => source.Type == type) is not { } source
            || !(await source.FindAsync(account.UserId, [itemId], cancellationToken)).ContainsKey(itemId))
        {
            return new SaveItemResult.NotFound();
        }

        return await saved.SaveAsync(account.UserId, type, itemId, clock.GetUtcNow(), cancellationToken) switch
        {
            SavedItemChange.Done => new SaveItemResult.Saved(),
            SavedItemChange.Full => new SaveItemResult.Full(),
            SavedItemChange.NotEligible => new SaveItemResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected save outcome.")
        };
    }
}
