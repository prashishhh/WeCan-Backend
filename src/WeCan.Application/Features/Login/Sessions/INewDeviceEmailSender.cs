namespace WeCan.Application.Features.Login.Sessions;

/// <summary>Tells the account holder by email that a new device signed in.</summary>
public interface INewDeviceEmailSender
{
    /// <summary>
    /// Returns true once the provider accepts the message. A failure never affects the sign-in and is never retried
    /// automatically. The message names only the device kind and the time, never a network address.
    /// </summary>
    /// <param name="email">The account's confirmed email address.</param>
    /// <param name="deviceLabel">The coarse device kind, such as iPhone.</param>
    /// <param name="signedInAt">When the device signed in.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendNewDeviceAsync(string email, string deviceLabel, DateTimeOffset signedInAt,
        CancellationToken cancellationToken);
}
