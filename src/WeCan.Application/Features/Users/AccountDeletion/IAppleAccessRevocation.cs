namespace WeCan.Application.Features.Users.AccountDeletion;

/// <summary>
/// Revokes WeCan's access to the account's Apple ID through Apple's token revocation endpoint, as Apple requires when
/// an account that used Sign in with Apple is deleted (TN3194).
/// </summary>
public interface IAppleAccessRevocation
{
    /// <summary>
    /// Revokes the Apple refresh token kept for the account's linked Apple ID and, once Apple accepts, removes it.
    /// Never throws for an Apple failure: the deletion goes ahead either way.
    /// </summary>
    Task<AppleRevocation> RevokeAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>The outcome of revoking Apple access.</summary>
public enum AppleRevocation
{
    /// <summary>The account has no Apple ID linked. Nothing to do.</summary>
    NotLinked = 1,

    /// <summary>Apple accepted the revocation.</summary>
    Revoked = 2,

    /// <summary>
    /// No token was kept, Apple is not configured or Apple refused or did not answer. The person can stop using Sign
    /// in with Apple for WeCan in their Apple ID settings.
    /// </summary>
    NotRevoked = 3
}
