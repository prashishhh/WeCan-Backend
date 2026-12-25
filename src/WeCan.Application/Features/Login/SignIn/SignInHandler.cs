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
/// it, handled by <c>ReactivateAccountHandler</c>. A suspended or banned one learns the rule and the end on the account
/// page, and never gets a session.
/// </para>
/// </remarks>
public sealed class SignInHandler(
    PasswordGate gate,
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
        ArgumentNullException.ThrowIfNull(command.Device);
        cancellationToken.ThrowIfCancellationRequested();
        switch (await gate.CheckAsync(command.Login, command.Password, command.ClientAddress, cancellationToken))
        {
            case PasswordGateResult.Accepted accepted:
                return await AcceptedAsync(accepted.Account, command, cancellationToken);
            case PasswordGateResult.Rejected:
                return new SignInResult.InvalidCredentials();
            case PasswordGateResult.Limited limited:
                return new SignInResult.Limited(limited.RetryAfter);
            default:
                throw new InvalidOperationException("Unexpected password result.");
        }
    }

    private async Task<SignInResult> AcceptedAsync(PasswordCheck.Matched account, SignInCommand command,
        CancellationToken cancellationToken)
    {
        switch (account.Status)
        {
            case AccountStatus.Active:
                if (command.Link is { } link)
                {
                    await AcceptLinkAsync(account.UserId, link, cancellationToken);
                }

                return await admission.AdmitAsync(account.UserId, command.Device, replacing: null,
                    account.CredentialStamp, cancellationToken);
            case AccountStatus.PendingDeletion or AccountStatus.Deactivated:
                // Admission offers the choice to keep or reactivate the account; no session starts and nothing is
                // linked.
                return await admission.AdmitAsync(account.UserId, command.Device, replacing: null,
                    account.CredentialStamp, cancellationToken);
            default:
                return await admission.RefuseAsync(account.UserId, account.CredentialStamp, cancellationToken);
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
}
