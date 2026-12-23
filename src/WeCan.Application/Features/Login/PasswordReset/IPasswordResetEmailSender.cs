namespace WeCan.Application.Features.Login.PasswordReset;

/// <summary>Sends the emails of a password reset: the reset code and the notice that the password changed.</summary>
public interface IPasswordResetEmailSender
{
    /// <summary>Returns true once the provider accepts the message for delivery. Never logs the code.</summary>
    /// <param name="email">The account's confirmed email address.</param>
    /// <param name="code">The six-digit reset code.</param>
    /// <param name="expiresIn">How long the code works, stated in the message.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendPasswordResetCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken);

    /// <summary>
    /// Tells the account holder that the password was changed and every device signed out. Returns true once the
    /// provider accepts the message. A failure never undoes the change and is never retried automatically.
    /// </summary>
    /// <param name="email">The account's confirmed email address.</param>
    /// <param name="changedAt">When the password changed.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendPasswordChangedAsync(string email, DateTimeOffset changedAt, CancellationToken cancellationToken);
}
