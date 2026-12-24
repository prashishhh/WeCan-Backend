using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>
/// Remembers accepted sends by idempotency key, so a retried request replays the first result instead of sending
/// another code. Stores only keyed verifiers and the public response values, never request bodies or codes.
/// </summary>
public interface IRegistrationIdempotency
{
    /// <summary>
    /// Claims the key for this request, or reports the earlier use of it. A claim that was abandoned or has passed
    /// its retention period is taken over.
    /// </summary>
    Task<IdempotencyClaim> ClaimAsync(byte[] keyVerifier, byte[] requestFingerprint, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Records the accepted send so that retries replay it.</summary>
    Task CompleteAsync(byte[] keyVerifier, AcceptedSend send, CancellationToken cancellationToken);

    /// <summary>Removes an unfinished claim, so a retry with the same key runs again.</summary>
    Task ReleaseAsync(byte[] keyVerifier, CancellationToken cancellationToken);
}

/// <summary>The public values of an accepted send, as replayed for a retried request.</summary>
public sealed record AcceptedSend(Guid RegistrationId, string MaskedDestination, DeliveryChannel Channel,
    DateTimeOffset CodeExpiresAt, DateTimeOffset ResendAvailableAt);

/// <summary>The state of an idempotency key at the time of a request.</summary>
public abstract record IdempotencyClaim
{
    private IdempotencyClaim() { }

    /// <summary>The key was free and now belongs to this request.</summary>
    public sealed record Claimed : IdempotencyClaim;

    /// <summary>The same request already succeeded with this key.</summary>
    public sealed record Completed(AcceptedSend Send) : IdempotencyClaim;

    /// <summary>The same request with this key is still running.</summary>
    public sealed record Running : IdempotencyClaim;

    /// <summary>The key was used for a different request.</summary>
    public sealed record Conflict : IdempotencyClaim;
}
