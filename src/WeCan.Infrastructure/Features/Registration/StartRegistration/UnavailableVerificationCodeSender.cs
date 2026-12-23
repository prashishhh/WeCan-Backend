using WeCan.Application.Features.Registration.StartRegistration;

namespace WeCan.Infrastructure.Features.Registration.StartRegistration;

/// <summary>Default until an email provider adapter is configured. Sends nothing.</summary>
internal sealed class UnavailableVerificationCodeSender : IVerificationCodeSender
{
    public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken) => Task.FromResult(false);
}
