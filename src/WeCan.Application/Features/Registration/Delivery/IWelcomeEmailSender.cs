namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>Sends the one-time welcome message after an account is created.</summary>
public interface IWelcomeEmailSender
{
    /// <summary>
    /// Returns true once the provider accepts the message. A failure never affects the created account and is
    /// never retried automatically.
    /// </summary>
    Task<bool> SendWelcomeAsync(string email, string username, CancellationToken cancellationToken);
}
