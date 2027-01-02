using System.Security.Cryptography;
using System.Text;
using WeCan.Application.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration;

/// <summary>HMAC-SHA256 verifiers with a separate prefix for each purpose, so values never collide.</summary>
internal sealed class HmacVerificationHasher(VerificationKey key) : IVerificationHasher
{
    public byte[] DestinationKey(string lookupKey) => Hash($"destination:{lookupKey}");

    public byte[] CodeVerifier(Guid challengeId, string code) => Hash($"code:{challengeId:N}:{code}");

    public byte[] TokenVerifier(string token) => Hash($"registration-token:{token}");

    public byte[] PasswordResetTokenVerifier(string token) => Hash($"password-reset-token:{token}");

    public byte[] ExternalTicketVerifier(string ticket) => Hash($"external-ticket:{ticket}");

    public byte[] HandoffVerifier(string code) => Hash($"registration-handoff:{code}");

    public byte[] LinkOfferVerifier(string offer) => Hash($"provider-link-offer:{offer}");

    public byte[] SessionConfirmationVerifier(string confirmation) => Hash($"session-confirmation:{confirmation}");

    public byte[] ConfirmationCodeVerifier(string code) => Hash($"confirmation-code:{code}");

    public byte[] StaffSessionVerifier(string token) => Hash($"staff-session:{token}");

    public byte[] StaffInvitationVerifier(string token) => Hash($"staff-invitation:{token}");

    public byte[] IdempotencyKey(string operation, string key) => Hash($"idempotency:{operation}:{key}");

    public byte[] RequestFingerprint(string operation, string request) => Hash($"request:{operation}:{request}");

    public byte[] RateLimitKey(string limit, string partition) => Hash($"rate-limit:{limit}:{partition}");

    private byte[] Hash(string value) => HMACSHA256.HashData(key.Value.Span, Encoding.UTF8.GetBytes(value));
}
