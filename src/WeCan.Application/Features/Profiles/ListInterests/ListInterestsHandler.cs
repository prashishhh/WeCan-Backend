using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Profiles.ListInterests;

/// <summary>Lists the interests a Discovery profile can name.</summary>
public sealed class ListInterestsHandler(ICurrentCaller caller, IChoiceLists lists)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ListInterestsResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListInterestsResult.Forbidden();
        }

        return await lists.InterestsAsync(account.UserId, cancellationToken) is { } items
            ? new ListInterestsResult.Found(items)
            : new ListInterestsResult.NotEligible();
    }
}
