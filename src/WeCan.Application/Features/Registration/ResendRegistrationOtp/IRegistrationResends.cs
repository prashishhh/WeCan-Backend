using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.ResendRegistrationOtp;

/// <summary>Replaces the code of an unverified draft while enforcing per-destination send limits.</summary>
public interface IRegistrationResends
{
    /// <summary>
    /// Atomically checks that the draft is live and unverified, checks the destination's send quota, invalidates
    /// earlier codes, then stores the new challenge and the send.
    /// </summary>
    Task<ResendOutcome> TryReplaceChallengeAsync(ReplacementChallenge challenge, CancellationToken cancellationToken);
}

/// <summary>A new challenge for an existing draft. Holds only the keyed code verifier.</summary>
public sealed record ReplacementChallenge(
    Guid RegistrationId,
    Guid ChallengeId,
    byte[] CodeVerifier,
    DateTimeOffset RequestedAt);

/// <summary>The result of replacing a challenge.</summary>
public abstract record ResendOutcome
{
    private ResendOutcome() { }

    /// <summary>
    /// The new challenge is stored. Carries the draft's own method and destination, which resend never changes.
    /// </summary>
    public sealed record Replaced(RegistrationMethod Method, string Destination) : ResendOutcome;

    /// <summary>The draft is unknown, expired or already verified. Nothing was stored.</summary>
    public sealed record NotFound : ResendOutcome;

    /// <summary>The destination reached a send limit. Nothing was stored.</summary>
    public sealed record RateLimited(TimeSpan RetryAfter) : ResendOutcome;
}
