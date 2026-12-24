using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Profiles.ListLanguages;

/// <summary>Lists the languages a Discovery profile can name.</summary>
public sealed class ListLanguagesHandler(ICurrentCaller caller, IChoiceLists lists)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ListLanguagesResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListLanguagesResult.Forbidden();
        }

        return await lists.LanguagesAsync(account.UserId, cancellationToken) is { } items
            ? new ListLanguagesResult.Found(items)
            : new ListLanguagesResult.NotEligible();
    }
}
