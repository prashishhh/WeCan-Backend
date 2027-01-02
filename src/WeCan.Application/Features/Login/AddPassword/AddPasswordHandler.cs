using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.AddPassword;

/// <summary>Adds a password to the caller's account when it was made with Google or Apple and has none.</summary>
/// <remarks>
/// <para>
/// With a password the account can also sign in with its email address or phone number, and can then remove its
/// Google or Apple link. Adding a sign-in method is as sensitive as removing one, so the calling session must have
/// signed in or been confirmed within the last ten minutes. The password follows the sign-up rules.
/// </para>
/// <para>
/// An account that already has a password is refused: a password is changed by a reset, which signs every device out.
/// Adding one signs nobody out, because it changes how the account can sign in next time, not who is signed in now.
/// The account's email address gets a notice after the commit; a failed send never undoes the change.
/// </para>
/// </remarks>
public sealed class AddPasswordHandler(ICurrentCaller caller, IPasswordAdditions additions,
    IPasswordResetEmailSender emails, ILoginEvents events, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="password">The new password.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    public async Task<AddPasswordResult> HandleAsync(string? password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new AddPasswordResult.Forbidden();
        }

        if (string.IsNullOrEmpty(password))
        {
            return new AddPasswordResult.Rejected(PasswordProblem.TooShort);
        }

        var now = clock.GetUtcNow();
        switch (await additions.AddAsync(account.UserId, account.SessionId, now - SignInMethodRules.RecentSignIn,
                    password, now, cancellationToken))
        {
            case PasswordAdditionOutcome.Added added:
                // Committed: the notice goes out even if the app has gone.
                if (added.Email is { } email
                    && await emails.SendPasswordAddedAsync(email, now, CancellationToken.None))
                {
                    await events.RecordAsync(LoginEvents.PasswordAddedNotified, account.UserId, now,
                        CancellationToken.None);
                }

                return new AddPasswordResult.Added();
            case PasswordAdditionOutcome.SignInTooOld:
                return new AddPasswordResult.RecentSignInRequired();
            case PasswordAdditionOutcome.AlreadySet:
                return new AddPasswordResult.AlreadySet();
            case PasswordAdditionOutcome.NoSignInContact:
                return new AddPasswordResult.NoSignInContact();
            case PasswordAdditionOutcome.Rejected rejected:
                return new AddPasswordResult.Rejected(rejected.Problem);
            case PasswordAdditionOutcome.Unavailable:
                return new AddPasswordResult.Forbidden();
            default:
                throw new InvalidOperationException("Unexpected password addition outcome.");
        }
    }
}
