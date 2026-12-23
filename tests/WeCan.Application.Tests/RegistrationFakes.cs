using System.Text;
using WeCan.Application.Features.Registration;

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
