using WeCan.Application.Features.Users.AccountNames;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.GetAccountNames;

/// <summary>
/// Reads the caller's display name and username, and when each may next change, for the app's "Edit profile" screen.
/// </summary>
public sealed class GetAccountNamesHandler(ICurrentCaller caller, IAccountNames names, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<GetAccountNamesResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account
            || await names.ReadAsync(account.UserId, cancellationToken) is not { } state)
        {
            return new GetAccountNamesResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        return new GetAccountNamesResult.Found(state.DisplayName, state.Username,
            state.DisplayNameRequired ? null : NameChangeRules.NextDisplayNameChange(state.DisplayNameChangedAt, now),
            state.UsernameRequired ? null : NameChangeRules.NextUsernameChange(state.UsernameChangedAt, now),
            state.DisplayNameRequired, state.UsernameRequired);
    }
}
