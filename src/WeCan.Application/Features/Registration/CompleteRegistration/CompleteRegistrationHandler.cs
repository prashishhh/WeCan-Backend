namespace WeCan.Application.Features.Registration.CompleteRegistration;

/// <summary>
/// Creates the account from a finished email draft, then sends a welcome email. The person signs in afterwards;
/// completion never starts a session.
/// </summary>
/// <remarks>
/// Exactly one account can result from one draft. Concurrent or repeated submissions wait for the draft lock and then
/// find the credential gone. After a lost response, fresh verification routes the person to sign-in.
/// </remarks>
public sealed class CompleteRegistrationHandler(
    ICurrentRegistration caller,
    IRegistrationCompletions completions,
    IWelcomeEmailSender welcome)
{
    /// <summary>Runs the operation.</summary>
    public async Task<CompletionOutcome> HandleAsync(string? password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new CompletionOutcome.VerificationRequired();
        }

        if (string.IsNullOrEmpty(password))
        {
            return new CompletionOutcome.PasswordRejected(PasswordProblem.TooShort);
        }

        var outcome = await completions.CompleteAsync(access, password, cancellationToken);
        if (outcome is CompletionOutcome.Completed created)
        {
            // The account is already committed. The welcome email must neither undo it nor depend on the client
            // staying connected, so it ignores request cancellation and its result.
            _ = await welcome.SendWelcomeAsync(created.Email, created.Username, CancellationToken.None);
        }

        return outcome;
    }
}
