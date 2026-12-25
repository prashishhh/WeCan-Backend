using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.FindAccount;

/// <summary>Finds an account by its whole username, email address or phone number.</summary>
public sealed class FindAccountHandler(ICurrentStaff caller, IAccountReviews accounts)
{
    /// <summary>Runs the operation.</summary>
    public async Task<FindAccountResult> HandleAsync(string? query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new FindAccountResult.Forbidden();
        }

        return AccountSearch.TryCreate(query) is { } search
            ? new FindAccountResult.Searched(await accounts.SearchAsync(access.StaffId, search, cancellationToken))
            : new FindAccountResult.Invalid();
    }
}
