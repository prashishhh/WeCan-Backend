namespace WeCan.Application.Features.Registration.AuthenticateRegistration;

/// <summary>Looks up the live draft behind an opaque credential without storing the bearer value.</summary>
public interface IRegistrationTokens
{
    /// <summary>Requires a verified draft and an issued, unexpired, unrevoked token.</summary>
    Task<RegistrationAccess?> FindAsync(byte[] verifier, DateTimeOffset now, CancellationToken cancellationToken);
}
