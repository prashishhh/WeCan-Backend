using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>Default until WhatsApp is configured. Sends nothing, so phone sign-up reports delivery unavailable.</summary>
internal sealed class UnavailablePhoneCodeSender : IPhoneCodeSender
{
    public Task<bool> SendVerificationCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken) =>
        Task.FromResult(false);
}
