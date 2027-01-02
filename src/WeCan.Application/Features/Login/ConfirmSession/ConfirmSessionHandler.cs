using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ConfirmSession;

/// <summary>
/// Checks, on the sign-in page, that the person is the holder of the account whose session the app wants confirmed,
/// and returns a one-time code for the app.
/// </summary>
/// <remarks>
/// <para>
/// Unlike a sign-in it starts no session, sends no notice, links no provider and starts no sign-up. A password is
/// checked under the same limits as a sign-in, and a provider identity counts only when it is linked to the account.
/// </para>
/// <para>
/// The confirmation is looked up before anything is checked, and again when it is approved, so a password reset or a
/// sign-out in between ends it. Another account's proof leaves it open for a further try until it expires.
/// </para>
/// </remarks>
public sealed class ConfirmSessionHandler(ISessionConfirmations confirmations, PasswordGate gate,
    IExternalSignInTickets tickets, IExternalAccounts accounts, ILoginEvents events, IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<ConfirmSessionResult> HandleAsync(ConfirmSessionCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        // The token server accepts only S256 challenges, so a well-formed one is always present here.
        if (!ExternalSignInRules.IsWellFormedSecret(command.Confirmation)
            || !ExternalSignInRules.IsWellFormedCodeChallenge(command.CodeChallenge))
        {
            return new ConfirmSessionResult.Expired();
        }

        var verifier = hasher.SessionConfirmationVerifier(command.Confirmation!);
        if (await confirmations.FindOpenAsync(verifier, clock.GetUtcNow(), cancellationToken) is not { } holder)
        {
            return new ConfirmSessionResult.Expired();
        }

        Guid? proven;
        switch (command.Proof)
        {
            case null:
                return new ConfirmSessionResult.Open();
            case ConfirmationProof.Password password:
                switch (await gate.CheckAsync(password.Login, password.Value, password.ClientAddress,
                            cancellationToken))
                {
                    case PasswordGateResult.Accepted accepted:
                        proven = accepted.Account.UserId;
                        break;
                    case PasswordGateResult.Rejected:
                        return new ConfirmSessionResult.InvalidCredentials();
                    case PasswordGateResult.Limited limited:
                        return new ConfirmSessionResult.Limited(limited.RetryAfter);
                    default:
                        throw new InvalidOperationException("Unexpected password result.");
                }

                break;
            case ConfirmationProof.Provider provider:
                if (await ConsumeAsync(provider, cancellationToken) is not { } identity)
                {
                    // An old, used or foreign ticket: the page is shown as if the browser had none.
                    return new ConfirmSessionResult.Open();
                }

                proven = await accounts.FindLinkedAsync(identity, cancellationToken);
                break;
            default:
                throw new InvalidOperationException("Unexpected proof.");
        }

        if (proven != holder)
        {
            return new ConfirmSessionResult.OtherAccount();
        }

        var now = clock.GetUtcNow();
        if (command.Proof is ConfirmationProof.Provider)
        {
            await events.RecordAsync(LoginEvents.ExternalAuthenticated, holder, now, cancellationToken);
        }

        var code = ExternalSignInRules.GenerateSecret();
        return await confirmations.ApproveAsync(new SessionApproval(verifier, holder,
            hasher.ConfirmationCodeVerifier(code), command.CodeChallenge!, now,
            now + SessionConfirmationRules.CodeLifetime), cancellationToken)
            ? new ConfirmSessionResult.Confirmed(code)
            : new ConfirmSessionResult.Expired();
    }

    private async Task<ExternalIdentity?> ConsumeAsync(ConfirmationProof.Provider provider,
        CancellationToken cancellationToken) =>
        ExternalSignInRules.IsWellFormedSecret(provider.Ticket)
            ? await tickets.ConsumeAsync(hasher.ExternalTicketVerifier(provider.Ticket), provider.RequestBinding,
                clock.GetUtcNow(), cancellationToken)
            : null;
}
