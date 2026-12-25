using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.RemoveSavedItem;

/// <summary>Removes an item from the caller's list. This also works for an item that is no longer available.</summary>
public sealed class RemoveSavedItemHandler(ICurrentCaller caller, ISavedItems saved)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="typeCode">The code of the type, as the app sent it.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<RemoveSavedItemResult> HandleAsync(string typeCode, Guid itemId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new RemoveSavedItemResult.Forbidden();
        }

        if (SavedItemRules.Parse(typeCode) is not { } type)
        {
            return new RemoveSavedItemResult.NotFound();
        }

        return await saved.RemoveAsync(account.UserId, type, itemId, cancellationToken) switch
        {
            SavedItemChange.Done => new RemoveSavedItemResult.Removed(),
            SavedItemChange.NotEligible => new RemoveSavedItemResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected removal outcome.")
        };
    }
}
