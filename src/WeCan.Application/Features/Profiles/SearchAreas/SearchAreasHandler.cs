using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Profiles.SearchAreas;

/// <summary>
/// Finds the cities and municipalities of Nepal by name, in English or Nepali, for the area question of a Discovery
/// profile. The person picks one, so the app never needs their position.
/// </summary>
public sealed class SearchAreasHandler(ICurrentCaller caller, IChoiceLists lists)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<SearchAreasResult> HandleAsync(string? query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SearchAreasResult.Forbidden();
        }

        if (AreaQuery.TryCreate(query) is not { } text)
        {
            return new SearchAreasResult.Invalid();
        }

        return await lists.SearchAreasAsync(account.UserId, text, cancellationToken) is { } items
            ? new SearchAreasResult.Found(items)
            : new SearchAreasResult.NotEligible();
    }
}
