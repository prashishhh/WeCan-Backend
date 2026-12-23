namespace WeCan.Application.Features.Login.SignInMethods;

/// <summary>
/// Tells the account holder by email that a Google or Apple sign-in was linked to or removed from the account.
/// </summary>
public interface ISignInMethodEmailSender
{
    /// <summary>
    /// Returns true once the provider accepts the message. A failure never undoes the change and is never retried
    /// automatically. The message names only the provider and the time.
    /// </summary>
    /// <param name="email">The account's confirmed email address.</param>
    /// <param name="providerName">The provider's display name, such as Google.</param>
    /// <param name="linked">True for a new link, false for a removed one.</param>
    /// <param name="changedAt">When the change happened.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendSignInMethodChangedAsync(string email, string providerName, bool linked, DateTimeOffset changedAt,
        CancellationToken cancellationToken);
}
