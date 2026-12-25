using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.SignInStaff;

/// <summary>Signs a member of the team in to the dashboard with an email address, a password and an authenticator code.</summary>
/// <remarks>
/// <para>
/// The three parts are checked in one step, so nobody learns that a password was right without the code. The limits
/// count every attempt before any password is hashed, whether or not the address has an account.
/// </para>
/// <para>
/// An account of the app is never enough here, and a staff account does not work in the app (decision 0006).
/// </para>
/// </remarks>
public sealed class SignInStaffHandler(ISharedRateLimits limits, IStaffSessions sessions, IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Attempts per network address, shared by every server.</summary>
    public static readonly SharedLimit PerAddress =
        new("staff-login-address", StaffRules.AttemptsPerAddress, StaffRules.AttemptWindow);

    /// <summary>Attempts per email address, shared by every server.</summary>
    public static readonly SharedLimit PerEmail =
        new("staff-login-email", StaffRules.AttemptsPerEmail, StaffRules.AttemptWindow);

    /// <summary>Runs the operation.</summary>
    public async Task<SignInStaffResult> HandleAsync(SignInStaffCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrEmpty(command.ClientAddress);
        cancellationToken.ThrowIfCancellationRequested();
        if (await limits.TryAcquireAsync(PerAddress, command.ClientAddress, cancellationToken) is { } addressWait)
        {
            return new SignInStaffResult.Limited(addressWait);
        }

        if (EmailDestination.TryCreate(command.Email) is not { } email || string.IsNullOrEmpty(command.Password)
            || command.Password.Length > LoginLimits.MaxPasswordLength || string.IsNullOrWhiteSpace(command.Code))
        {
            return new SignInStaffResult.InvalidCredentials();
        }

        if (await limits.TryAcquireAsync(PerEmail, email.LookupKey, cancellationToken) is { } emailWait)
        {
            return new SignInStaffResult.Limited(emailWait);
        }

        var token = StaffRules.GenerateToken();
        var started = await sessions.StartAsync(new StaffSignInAttempt(email.LookupKey, command.Password, command.Code,
            hasher.StaffSessionVerifier(token), clock.GetUtcNow()), cancellationToken);
        return started is null
            ? new SignInStaffResult.InvalidCredentials()
            : new SignInStaffResult.SignedIn(token, started.ExpiresAt);
    }
}
