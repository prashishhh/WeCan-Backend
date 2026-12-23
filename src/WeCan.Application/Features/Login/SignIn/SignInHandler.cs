using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>
/// Checks an email address and password for the sign-in page and, when they are right, starts a device session.
/// The page then issues an authorization code for that session; this operation never issues tokens itself.
/// </summary>
/// <remarks>
/// <para>
/// The network limit is counted first, then the email limit, and only then is the password checked, so a refused
/// attempt costs no password hashing. Both limits count every attempt, whether or not an account exists, so being
/// limited reveals nothing about the address.
/// </para>
/// <para>
/// An unknown address, an address without a password and a wrong password give the same answer and take about the
/// same time. Only after a correct password does the answer say that the account cannot sign in.
/// </para>
/// <para>
/// With five devices already signed in, no session starts. The person gets a single-use token to choose a device to
/// sign out, handled by <c>ReplaceDeviceHandler</c>.
/// </para>
/// </remarks>
public sealed class SignInHandler(
    ISharedRateLimits limits,
    IPasswordCredentials credentials,
    ILoginEvents events,
    DeviceAdmission admission,
    TimeProvider clock)
{
    /// <summary>Attempts per client network address, shared by every server.</summary>
    public static readonly SharedLimit PerAddress =
        new("login-address", LoginLimits.AttemptsPerAddress, LoginLimits.Window);

    /// <summary>Attempts per email address, shared by every server.</summary>
    public static readonly SharedLimit PerEmail =
        new("login-email", LoginLimits.AttemptsPerEmail, LoginLimits.Window);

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

        var email = EmailDestination.TryCreate(command.Email);
        if (email is null || string.IsNullOrEmpty(command.Password)
            || command.Password.Length > LoginLimits.MaxPasswordLength)
        {
            // Nothing identifies an account, so nothing is counted against one. The network limit still applies.
            await events.RecordAsync(LoginEvents.Failed, null, clock.GetUtcNow(), cancellationToken);
            return new SignInResult.InvalidCredentials();
        }

        if (await limits.TryAcquireAsync(PerEmail, email.LookupKey, cancellationToken) is { } emailWait)
        {
            return await LimitedAsync(emailWait, cancellationToken);
        }

        var check = await credentials.CheckAsync(email.LookupKey, command.Password, cancellationToken);
        switch (check)
        {
            case PasswordCheck.Matched { Status: AccountStatus.Active } matched:
                return await admission.AdmitAsync(matched.UserId, command.Device, replacing: null, cancellationToken);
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

    private async Task<SignInResult> LimitedAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        await events.RecordAsync(LoginEvents.Limited, null, clock.GetUtcNow(), cancellationToken);
        return new SignInResult.Limited(wait);
    }
}
