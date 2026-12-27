using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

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
/// to an account, the person is offered to link the identity by signing in to that account with its password: a
/// single-use offer, valid five minutes and bound to this authorization request, waits for that password. Otherwise a verified sign-up draft is started,
/// or the identity's live draft resumed, and the app gets a one-time code bound to its PKCE challenge.
/// </para>
/// </remarks>
public sealed class ExternalSignInHandler(
    IExternalSignInTickets tickets,
    IExternalAccounts accounts,
    IProviderLinkOffers offers,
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
        ArgumentNullException.ThrowIfNull(command.OfferBinding);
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
                return await OfferLinkAsync(identity, command.OfferBinding, now, cancellationToken);
            case ExternalResolution.SignUpStarted:
                return new ExternalSignInResult.SignUp(code, ExternalSignInRules.StoredName(identity.Provider));
            default:
                throw new InvalidOperationException("Unexpected provider resolution.");
        }
    }

    // Stores the offer to link the identity after the password of the account that has its address. Only the keyed
    // verifier and the normalized address are stored; the address is never shown on the page.
    private async Task<ExternalSignInResult> OfferLinkAsync(ExternalIdentity identity, byte[] binding,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var lookup = EmailDestination.TryCreate(identity.VerifiedEmail)?.LookupKey
            ?? throw new InvalidOperationException("An address in use must be a usable verified address.");
        var offer = ExternalSignInRules.GenerateSecret();
        var expiresAt = now + SignInMethodRules.LinkOfferLifetime;
        await offers.CreateAsync(new NewLinkOffer(Guid.NewGuid(), hasher.LinkOfferVerifier(offer), binding,
            identity.Provider, identity.Subject, lookup, now, expiresAt), cancellationToken);
        return new ExternalSignInResult.AddressInUse(ExternalSignInRules.StoredName(identity.Provider), offer,
            expiresAt);
    }
}
