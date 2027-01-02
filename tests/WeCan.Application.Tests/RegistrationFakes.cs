using System.Text;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Tests;

/// <summary>Deterministic stand-ins for the registration ports.</summary>
internal static class RegistrationFakes
{
    public static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public sealed class Clock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = Now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    public sealed class Hasher : IVerificationHasher
    {
        public byte[] DestinationKey(string lookupKey) => Encoding.UTF8.GetBytes("key:" + lookupKey);
        public byte[] CodeVerifier(Guid challengeId, string code) => Encoding.UTF8.GetBytes($"verifier:{challengeId}:{code}");
        public byte[] TokenVerifier(string token) => Encoding.UTF8.GetBytes("token:" + token);
        public byte[] PasswordResetTokenVerifier(string token) => Encoding.UTF8.GetBytes("reset-token:" + token);
        public byte[] ExternalTicketVerifier(string ticket) => Encoding.UTF8.GetBytes("ticket:" + ticket);
        public byte[] HandoffVerifier(string code) => Encoding.UTF8.GetBytes("handoff:" + code);

        public byte[] LinkOfferVerifier(string offer) => Encoding.UTF8.GetBytes("link-offer:" + offer);
        public byte[] SessionConfirmationVerifier(string confirmation) =>
            Encoding.UTF8.GetBytes("session-confirmation:" + confirmation);
        public byte[] ConfirmationCodeVerifier(string code) => Encoding.UTF8.GetBytes("confirmation-code:" + code);
        public byte[] StaffSessionVerifier(string token) => Encoding.UTF8.GetBytes("staff-session:" + token);
        public byte[] StaffInvitationVerifier(string token) => Encoding.UTF8.GetBytes("staff-invitation:" + token);
        public byte[] IdempotencyKey(string operation, string key) => Encoding.UTF8.GetBytes($"idem:{operation}:{key}");
        public byte[] RequestFingerprint(string operation, string request) =>
            Encoding.UTF8.GetBytes($"request:{operation}:{request}");
        public byte[] RateLimitKey(string limit, string partition) => Encoding.UTF8.GetBytes($"rate:{limit}:{partition}");
    }

    public sealed class Sender(bool available = true) : IVerificationCodeSender
    {
        public List<(string Email, string Code)> Sent { get; } = [];

        public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Sent.Add((email, code));
            return Task.FromResult(available);
        }
    }

    public sealed class PhoneSender(bool available = true) : IPhoneCodeSender
    {
        public List<(string Number, string Code)> Sent { get; } = [];

        public Task<bool> SendVerificationCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken)
        {
            Sent.Add((phoneNumber, code));
            return Task.FromResult(available);
        }
    }

    /// <summary>Accepts Nepal mobile numbers written with spaces or dashes. The real parser has its own tests.</summary>
    public sealed class PhoneNumbers : IPhoneNumberParser
    {
        public PhoneDestination? TryParse(string? input)
        {
            var compact = input?.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
            return compact is { Length: 14 } && compact.StartsWith("+9779", StringComparison.Ordinal)
                ? PhoneDestination.TryCreate(compact, 977)
                : null;
        }
    }

    /// <summary>A budget counter that never runs out.</summary>
    public sealed class Budget : ISharedRateLimits, IMessageBudgetAlerts
    {
        private int count;

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken) =>
            Task.FromResult<TimeSpan?>(null);

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => Task.FromResult(new SharedLimitUsage(++count, null));

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Reset.Add((limit.Name, partition));
            return Task.CompletedTask;
        }

        public List<(string Limit, string Partition)> Reset { get; } = [];

        public void BudgetReached(int percentage, int dailyLimit)
        {
        }
    }

    /// <summary>Email and WhatsApp delivery over the recording senders, with WhatsApp configured unless stated.</summary>
    public static RegistrationCodeDelivery Delivery(Sender email, PhoneSender? phone = null, bool whatsApp = true)
    {
        var budget = new Budget();
        return new RegistrationCodeDelivery(email,
            new PhoneCodeDelivery(phone ?? new PhoneSender(), budget, budget,
                whatsApp ? new PhoneDeliverySettings(true, 1_000) : PhoneDeliverySettings.Disabled),
            new PhoneNumbers());
    }

    /// <summary>Keeps idempotency records in memory with the same claim rules as the database store.</summary>
    public sealed class Idempotency : IRegistrationIdempotency
    {
        public Dictionary<string, (byte[] Fingerprint, AcceptedSend? Send)> Records { get; } = [];
        public int Releases { get; private set; }

        public Task<IdempotencyClaim> ClaimAsync(byte[] keyVerifier, byte[] requestFingerprint, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var key = Convert.ToBase64String(keyVerifier);
            if (!Records.TryGetValue(key, out var record))
            {
                Records[key] = (requestFingerprint, null);
                return Task.FromResult<IdempotencyClaim>(new IdempotencyClaim.Claimed());
            }

            IdempotencyClaim claim = !record.Fingerprint.AsSpan().SequenceEqual(requestFingerprint)
                ? new IdempotencyClaim.Conflict()
                : record.Send is { } send ? new IdempotencyClaim.Completed(send) : new IdempotencyClaim.Running();
            return Task.FromResult(claim);
        }

        public Task CompleteAsync(byte[] keyVerifier, AcceptedSend send, CancellationToken cancellationToken)
        {
            var key = Convert.ToBase64String(keyVerifier);
            Records[key] = (Records[key].Fingerprint, send);
            return Task.CompletedTask;
        }

        public Task ReleaseAsync(byte[] keyVerifier, CancellationToken cancellationToken)
        {
            Releases++;
            Records.Remove(Convert.ToBase64String(keyVerifier));
            return Task.CompletedTask;
        }
    }
}
