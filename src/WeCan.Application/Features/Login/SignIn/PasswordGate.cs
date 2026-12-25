using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>
/// Checks an email address or phone number and a password, under the limits shared by every page that asks for them.
/// </summary>
/// <remarks>
/// The network limit is counted first, then the limit for the email address or phone number, and only then is the
/// password checked, so a refused attempt costs no password hashing. The limits count every attempt, whether or not an
/// account exists, so being limited reveals nothing about the address or number.
/// </remarks>
public sealed class PasswordGate(ISharedRateLimits limits, IPasswordCredentials credentials,
    IPhoneNumberParser phoneNumbers, ILoginEvents events, TimeProvider clock)
{
    /// <summary>Checks one attempt.</summary>
    /// <param name="login">The email address or phone number, as typed.</param>
    /// <param name="password">The password.</param>
    /// <param name="clientAddress">The client's network address.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<PasswordGateResult> CheckAsync(string? login, string? password, string clientAddress,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientAddress);
        if (await limits.TryAcquireAsync(SignInHandler.PerAddress, clientAddress, cancellationToken) is { } addressWait)
        {
            return await LimitedAsync(addressWait, cancellationToken);
        }

        var name = LoginName.Parse(login, phoneNumbers);
        if (name is null || string.IsNullOrEmpty(password) || password.Length > LoginLimits.MaxPasswordLength)
        {
            // Nothing identifies an account, so nothing is counted against one. The network limit still applies.
            return await RejectedAsync(userId: null, cancellationToken);
        }

        var perName = name.Kind == LoginNameKind.Phone ? SignInHandler.PerPhone : SignInHandler.PerEmail;
        if (await limits.TryAcquireAsync(perName, name.LookupKey, cancellationToken) is { } nameWait)
        {
            return await LimitedAsync(nameWait, cancellationToken);
        }

        return await credentials.CheckAsync(name, password, cancellationToken) switch
        {
            PasswordCheck.Matched matched => new PasswordGateResult.Accepted(matched),
            PasswordCheck.WrongPassword wrong => await RejectedAsync(wrong.UserId, cancellationToken),
            PasswordCheck.NoMatch none => await RejectedAsync(none.UserId, cancellationToken),
            _ => throw new InvalidOperationException("Unexpected password check.")
        };
    }

    private async Task<PasswordGateResult> RejectedAsync(Guid? userId, CancellationToken cancellationToken)
    {
        await events.RecordAsync(LoginEvents.Failed, userId, clock.GetUtcNow(), cancellationToken);
        return new PasswordGateResult.Rejected();
    }

    private async Task<PasswordGateResult> LimitedAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        await events.RecordAsync(LoginEvents.Limited, null, clock.GetUtcNow(), cancellationToken);
        return new PasswordGateResult.Limited(wait);
    }
}

/// <summary>The result of an attempt.</summary>
public abstract record PasswordGateResult
{
    private PasswordGateResult() { }

    /// <summary>The password is right. The state of the account decides what follows.</summary>
    public sealed record Accepted(PasswordCheck.Matched Account) : PasswordGateResult;

    /// <summary>The address or number is unknown or malformed, or the password is wrong.</summary>
    public sealed record Rejected : PasswordGateResult;

    /// <summary>Too many attempts. Nothing was checked.</summary>
    public sealed record Limited(TimeSpan RetryAfter) : PasswordGateResult;
}
