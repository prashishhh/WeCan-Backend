using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ListSignInMethods;

/// <summary>Lists the ways the caller's own account can sign in: its password and its linked providers.</summary>
/// <remarks>
/// Only a WeCan access token names an account here; a caller without one, or whose account is not active, is
/// refused. Provider subject identifiers and addresses are never returned.
/// </remarks>
public sealed class ListSignInMethodsHandler(ICurrentCaller caller, IProviderLinks links)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<ListSignInMethodsResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListSignInMethodsResult.Forbidden();
        }

        return await links.ListAsync(account.UserId, cancellationToken) is { } methods
            ? new ListSignInMethodsResult.Found(methods.HasPassword,
                [.. methods.Providers.Select(SignInMethodRules.ApiName)])
            : new ListSignInMethodsResult.Forbidden();
    }
}
