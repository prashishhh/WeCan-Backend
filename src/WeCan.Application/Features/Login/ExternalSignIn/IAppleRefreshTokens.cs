namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>
/// Keeps Apple's refresh token for each Apple ID that signs in, encrypted, so that WeCan's access can be revoked
/// through Apple when the account is deleted (Apple TN3194). WeCan never uses the token to call Apple otherwise.
/// </summary>
public interface IAppleRefreshTokens
{
    /// <summary>Stores or replaces the token for the Apple ID. The token is encrypted before it is written.</summary>
    /// <param name="subject">Apple's stable identifier for the person.</param>
    /// <param name="refreshToken">The refresh token from Apple's token response.</param>
    /// <param name="now">When the token was received.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task StoreAsync(string subject, string refreshToken, DateTimeOffset now, CancellationToken cancellationToken);
}
