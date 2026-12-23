using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.CompletePasswordReset;

/// <summary>
/// Sets a new password with a reset token, signs out every device of the account and tells the account holder.
/// </summary>
/// <remarks>
/// <para>
/// The new password follows the sign-up rules: 15 to 128 characters and not on the blocklist. Signing out every
/// device means that someone who knew the old password, or held a stolen device, loses access at once.
/// </para>
/// <para>
/// Once the change is committed, the sign-in attempt counts for the account's contact are cleared, so the account
/// holder can sign in straight away, and a notice goes to the confirmed email address, if any. These follow-up steps
/// never undo the change, and a failed notice is not retried.
/// </para>
/// </remarks>
public sealed class CompletePasswordResetHandler(
    IPasswordResetCompletions completions,
    IVerificationHasher hasher,
    ISharedRateLimits limits,
    IPasswordResetEmailSender emails,
    ILoginEvents events,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<CompletePasswordResetResult> HandleAsync(CompletePasswordResetCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(command.Password) || command.Password.Length > LoginLimits.MaxPasswordLength)
        {
            return command.Password is { Length: > 0 }
                ? new CompletePasswordResetResult.PasswordRejected(PasswordProblem.TooLong)
                : new CompletePasswordResetResult.Invalid();
        }

        if (!PasswordResetRules.IsWellFormedToken(command.ResetToken))
        {
            return new CompletePasswordResetResult.InvalidOrExpiredToken();
        }

        var now = clock.GetUtcNow();
        var outcome = await completions.CompleteAsync(hasher.PasswordResetTokenVerifier(command.ResetToken!),
            command.Password, now, cancellationToken);
        switch (outcome)
        {
            case ResetCompletionOutcome.Completed completed:
                await FollowUpAsync(completed, now);
                return new CompletePasswordResetResult.Completed();
            case ResetCompletionOutcome.InvalidToken:
                return new CompletePasswordResetResult.InvalidOrExpiredToken();
            case ResetCompletionOutcome.PasswordRejected rejected:
                return new CompletePasswordResetResult.PasswordRejected(rejected.Problem);
            default:
                throw new InvalidOperationException("Unexpected password reset outcome.");
        }
    }

    // The change is committed, so these run even if the client has gone away.
    private async Task FollowUpAsync(ResetCompletionOutcome.Completed completed, DateTimeOffset now)
    {
        if (completed.EmailLookupKey is { } emailKey)
        {
            await limits.ResetAsync(SignInHandler.PerEmail, emailKey, CancellationToken.None);
        }

        if (completed.PhoneNumber is { } phone)
        {
            await limits.ResetAsync(SignInHandler.PerPhone, phone, CancellationToken.None);
        }

        if (completed.Email is { } email
            && await emails.SendPasswordChangedAsync(email, now, CancellationToken.None))
        {
            await events.RecordAsync(LoginEvents.PasswordChangedNotified, completed.UserId, now,
                CancellationToken.None);
        }
    }
}
