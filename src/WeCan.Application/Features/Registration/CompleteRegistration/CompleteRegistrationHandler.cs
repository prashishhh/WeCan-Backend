using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Application.Features.Registration.CompleteRegistration;

/// <summary>
/// Creates the account from a finished draft, then welcomes it by email when it has an address. The person signs in
/// afterwards; completion never starts a session.
/// </summary>
/// <remarks>
/// <para>
/// Exactly one account can result from one draft. Concurrent or repeated submissions wait for the draft lock and then
/// find the credential gone. After a lost response, fresh verification routes the person to sign-in. A phone sign-up
/// gets no welcome message, because every WhatsApp message is paid and the app already shows the result.
/// </para>
/// <para>
/// An email or phone sign-up sets its password here. A Google or Apple sign-up has none: the provider is how the
/// person signs in, so a password sent for one is refused rather than ignored.
/// </para>
/// </remarks>
public sealed class CompleteRegistrationHandler(
    ICurrentRegistration caller,
    IRegistrationCompletions completions,
    IWelcomeEmailSender welcome)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="password">The new password, or null for a Google or Apple sign-up.</param>
    /// <param name="cancellationToken">Cancels the operation before the account is committed.</param>
    public async Task<CompletionOutcome> HandleAsync(string? password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new CompletionOutcome.VerificationRequired();
        }

        // Which sign-ups need a password is decided from the stored draft, never from the request.
        var outcome = await completions.CompleteAsync(access, password, cancellationToken);
        if (outcome is CompletionOutcome.Completed { Email: { } email } created)
        {
            // The account is already committed. The welcome email must neither undo it nor depend on the client
            // staying connected, so it ignores request cancellation and its result.
            _ = await welcome.SendWelcomeAsync(email, created.Username, CancellationToken.None);
        }

        return outcome;
    }
}
