using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>
/// Checks an email address or phone number and a password for the sign-in page and, when they are right, starts a
/// device session.
/// The page then issues an authorization code for that session; this operation never issues tokens itself.
/// </summary>
/// <remarks>
/// <para>
/// The network limit is counted first, then the limit for the email address or phone number, and only then is the
/// password checked, so a refused attempt costs no password hashing. The limits count every attempt, whether or not
/// an account exists, so being limited reveals nothing about the address or number.
/// </para>
/// <para>
/// An unknown address or number, one without a password and a wrong password give the same answer and take about
/// the same time. Only after a correct password does the answer say that the account cannot sign in.
/// </para>
/// <para>
/// With five devices already signed in, no session starts. The person gets a single-use token to choose a device to
/// sign out, handled by <c>ReplaceDeviceHandler</c>.
/// </para>
/// <para>
/// When the browser brought an offer to link a Google or Apple identity, the offer is accepted after a correct
/// password for an active account and before device admission, so the link holds whatever admission decides. The
/// account must still have the address the provider confirmed. A wrong password leaves the offer for another try
/// until it expires.
/// </para>
/// <para>
/// A correct password for an account pending deletion starts no session: the page offers the choice to keep the
/// account, handled by <c>CancelAccountDeletionHandler</c>. A deactivated account is offered the choice to reactivate
/// it, handled by <c>ReactivateAccountHandler</c>.
/// </para>
/// </remarks>
public sealed class SignInHandler(
    ISharedRateLimits limits,
    IPasswordCredentials credentials,
    IPhoneNumberParser phoneNumbers,
    ILoginEvents events,
    DeviceAdmission admission,
    IProviderLinks links,
    IVerificationHasher hasher,
    SignInMethodNotices notices,
    TimeProvider clock)
{
    /// <summary>Attempts per client network address, shared by every server.</summary>
    public static readonly SharedLimit PerAddress =
        new("login-address", LoginLimits.AttemptsPerAddress, LoginLimits.Window);

    /// <summary>Attempts per email address, shared by every server.</summary>
    public static readonly SharedLimit PerEmail =
        new("login-email", LoginLimits.AttemptsPerEmail, LoginLimits.Window);

    /// <summary>Attempts per phone number, shared by every server. Every spelling of a number shares one count.</summary>
    public static readonly SharedLimit PerPhone =
        new("login-phone", LoginLimits.AttemptsPerPhone, LoginLimits.Window);

    /// <summary>Runs the operation.</summary>
    public async Task<SignInResult> HandleAsync(SignInCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrEmpty(command.ClientAddress);
        ArgumentNullException.ThrowIfNull(command.Device);
        cancellationToken.ThrowIfCancellationRequested();

        if (await limits.TryAcquireAsync(PerAddress, command.ClientAddress, cancellationToken) is { } addressWait)
        {
            return await LimitedAsync(addressWait, cancellationToken);
        }

        var name = LoginName.Parse(command.Login, phoneNumbers);
        if (name is null || string.IsNullOrEmpty(command.Password)
            || command.Password.Length > LoginLimits.MaxPasswordLength)
        {
            // Nothing identifies an account, so nothing is counted against one. The network limit still applies.
            await events.RecordAsync(LoginEvents.Failed, null, clock.GetUtcNow(), cancellationToken);
            return new SignInResult.InvalidCredentials();
        }

        var perName = name.Kind == LoginNameKind.Phone ? PerPhone : PerEmail;
        if (await limits.TryAcquireAsync(perName, name.LookupKey, cancellationToken) is { } nameWait)
        {
            return await LimitedAsync(nameWait, cancellationToken);
        }

        var check = await credentials.CheckAsync(name, command.Password, cancellationToken);
        switch (check)
        {
            case PasswordCheck.Matched { Status: AccountStatus.Active } matched:
                if (command.Link is { } link)
                {
                    await AcceptLinkAsync(matched.UserId, link, cancellationToken);
                }

                return await admission.AdmitAsync(matched.UserId, command.Device, replacing: null,
                    matched.CredentialStamp, cancellationToken);
            case PasswordCheck.Matched { Status: AccountStatus.PendingDeletion or AccountStatus.Deactivated } pending:
                // Admission offers the choice to keep or reactivate the account; no session starts and nothing is
                // linked.
                return await admission.AdmitAsync(pending.UserId, command.Device, replacing: null,
                    pending.CredentialStamp, cancellationToken);
            case PasswordCheck.Matched matched:
                await events.RecordAsync(LoginEvents.Refused, matched.UserId, clock.GetUtcNow(), cancellationToken);
                return new SignInResult.AccountUnavailable();
            case PasswordCheck.WrongPassword wrong:
                await events.RecordAsync(LoginEvents.Failed, wrong.UserId, clock.GetUtcNow(), cancellationToken);
                return new SignInResult.InvalidCredentials();
            case PasswordCheck.NoMatch none:
                await events.RecordAsync(LoginEvents.Failed, none.UserId, clock.GetUtcNow(), cancellationToken);
                return new SignInResult.InvalidCredentials();
            default:
                throw new InvalidOperationException("Unexpected password check.");
        }
    }

    // Links the offered identity to the account whose password was just entered. A malformed, foreign, used or expired
    // offer, or an account that no longer qualifies, links nothing and never stops the sign-in.
    private async Task AcceptLinkAsync(Guid userId, LinkOffer link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link.RequestBinding);
        if (!ExternalSignInRules.IsWellFormedSecret(link.Token))
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (await links.AcceptOfferAsync(userId, hasher.LinkOfferVerifier(link.Token!), link.RequestBinding, now,
                cancellationToken) is LinkOfferOutcome.Linked linked)
        {
            await notices.SendAsync(userId, linked.Email, linked.Provider, linked: true, now);
        }
    }

    private async Task<SignInResult> LimitedAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        await events.RecordAsync(LoginEvents.Limited, null, clock.GetUtcNow(), cancellationToken);
        return new SignInResult.Limited(wait);
    }
}
