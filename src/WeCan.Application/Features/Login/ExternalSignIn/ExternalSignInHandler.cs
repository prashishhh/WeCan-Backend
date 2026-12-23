using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>
/// Finishes a Google or Apple sign-in at the authorization request that started it: signs in the linked account,
/// or hands a new person's sign-up to the app.
/// </summary>
/// <remarks>
/// <para>
/// The ticket works once and only for its own request, so a ticket copied from another browser, or replayed, leads
/// nowhere. A linked account goes through the same device admission as a password sign-in: the five-device limit,
/// the new-device email and the refusal of an account that may not sign in.
/// </para>
/// <para>
/// A provider identity is never linked to an account by email. When the verified provider address already belongs
/// to an account, the person is asked to sign in to that account first. Otherwise a verified sign-up draft is started,
/// or the identity's live draft resumed, and the app gets a one-time code bound to its PKCE challenge.
/// </para>
/// </remarks>
public sealed class ExternalSignInHandler(
    IExternalSignInTickets tickets,
    IExternalAccounts accounts,
    IVerificationHasher hasher,
    ILoginEvents events,
    DeviceAdmission admission,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<ExternalSignInResult> HandleAsync(ExternalSignInCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.RequestBinding);
        ArgumentNullException.ThrowIfNull(command.Device);
        cancellationToken.ThrowIfCancellationRequested();

        // The token server accepts only S256 challenges, so a well-formed one is always present here.
        if (!ExternalSignInRules.IsWellFormedSecret(command.Ticket)
            || !ExternalSignInRules.IsWellFormedCodeChallenge(command.CodeChallenge))
        {
            return new ExternalSignInResult.TicketRejected();
        }

        var now = clock.GetUtcNow();
        if (await tickets.ConsumeAsync(hasher.ExternalTicketVerifier(command.Ticket!), command.RequestBinding, now,
                cancellationToken) is not { } identity)
        {
            return new ExternalSignInResult.TicketRejected();
        }

        var code = ExternalSignInRules.GenerateSecret();
        var resolution = await accounts.ResolveAsync(identity, new ProviderSignUp(Guid.NewGuid(), Guid.NewGuid(),
            hasher.HandoffVerifier(code), command.CodeChallenge!, now), cancellationToken);
        switch (resolution)
        {
            case ExternalResolution.Linked linked:
                await events.RecordAsync(LoginEvents.ExternalAuthenticated, linked.UserId, now, cancellationToken);
                // A provider sign-in has no password whose reset could race it, so no credential stamp is checked.
                return new ExternalSignInResult.Account(await admission.AdmitAsync(linked.UserId, command.Device,
                    replacing: null, credentialStamp: null, cancellationToken));
            case ExternalResolution.AddressInUse:
                await events.RecordAsync(LoginEvents.ExternalAddressInUse, null, now, cancellationToken);
                return new ExternalSignInResult.AddressInUse(ExternalSignInRules.StoredName(identity.Provider));
            case ExternalResolution.SignUpStarted:
                return new ExternalSignInResult.SignUp(code);
            default:
                throw new InvalidOperationException("Unexpected provider resolution.");
        }
    }
}
