using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Profiles.ListActivityCategories;

/// <summary>Lists the categories that WE CAN NOW and Activities share.</summary>
public sealed class ListActivityCategoriesHandler(ICurrentCaller caller, IChoiceLists lists)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ListActivityCategoriesResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListActivityCategoriesResult.Forbidden();
        }

        return await lists.ActivityCategoriesAsync(account.UserId, cancellationToken) is { } items
            ? new ListActivityCategoriesResult.Found(items)
            : new ListActivityCategoriesResult.NotEligible();
    }
}
