namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>Delivers verification codes through the configured provider.</summary>
public interface IVerificationCodeSender
{
    /// <summary>Returns true once the provider accepts the message for delivery. Never logs the code.</summary>
    Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken);
}
