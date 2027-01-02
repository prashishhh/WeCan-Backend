using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.UnlinkSignInMethod;

/// <summary>Removes a Google or Apple link from the caller's own account.</summary>
/// <remarks>
/// <para>
/// Removing a sign-in method is a sensitive change, so the calling session must have signed in or been confirmed
/// within the last ten minutes; an older session is asked to confirm who is using it. The change is refused when the
/// link is the account's only way to sign in.
/// </para>
/// <para>
/// The account's email address, when it has one, gets a notice of the change. Sessions stay signed in: removing a
/// link changes how the account signs in next time, not who is signed in now.
/// </para>
/// </remarks>
public sealed class UnlinkSignInMethodHandler(ICurrentCaller caller, IProviderLinks links,
    SignInMethodNotices notices, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="provider">The provider's API name, <c>google</c> or <c>apple</c>.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    public async Task<UnlinkSignInMethodResult> HandleAsync(string? provider, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new UnlinkSignInMethodResult.Forbidden();
        }

        // An unknown name is answered like a provider that is not linked.
        if (SignInMethodRules.FromApiName(provider) is not { } chosen)
        {
            return new UnlinkSignInMethodResult.NotLinked();
        }

        var now = clock.GetUtcNow();
        switch (await links.UnlinkAsync(account.UserId, account.SessionId, chosen,
                    now - SignInMethodRules.RecentSignIn, now, cancellationToken))
        {
            case UnlinkOutcome.Unlinked unlinked:
                await notices.SendAsync(account.UserId, unlinked.Email, chosen, linked: false, now);
                return new UnlinkSignInMethodResult.Unlinked();
            case UnlinkOutcome.NotLinked:
                return new UnlinkSignInMethodResult.NotLinked();
            case UnlinkOutcome.LastMethod:
                return new UnlinkSignInMethodResult.LastMethod();
            case UnlinkOutcome.SignInTooOld:
                return new UnlinkSignInMethodResult.RecentSignInRequired();
            case UnlinkOutcome.Unavailable:
                return new UnlinkSignInMethodResult.Forbidden();
            default:
                throw new InvalidOperationException("Unexpected unlink outcome.");
        }
    }
}
