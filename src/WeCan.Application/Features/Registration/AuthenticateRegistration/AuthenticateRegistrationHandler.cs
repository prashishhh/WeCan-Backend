using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.AuthenticateRegistration;

/// <summary>Validates the opaque credential issued by OTP verification, independently of account sessions.</summary>
public sealed class AuthenticateRegistrationHandler(IRegistrationTokens tokens, IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Rejects malformed credentials before hashing or opening a database connection.</summary>
    public Task<RegistrationAccess?> HandleAsync(string? token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return RegistrationToken.IsWellFormed(token)
            ? tokens.FindAsync(hasher.TokenVerifier(token!), clock.GetUtcNow(), cancellationToken)
            : Task.FromResult<RegistrationAccess?>(null);
    }
}
