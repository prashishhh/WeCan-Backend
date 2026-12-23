namespace WeCan.Application.Features.Registration.VerifyRegistrationOtp;

/// <summary>Checks registration codes and records the result, serialized per destination.</summary>
public interface IRegistrationVerifications
{
    /// <summary>
    /// In one transaction: checks the code against the draft's live challenge, counts a wrong guess, and on success
    /// consumes the challenge and decides the next step. Stores the token verifier only for a new or resumed draft.
    /// </summary>
    Task<VerificationOutcome> VerifyAsync(OtpAttempt attempt, CancellationToken cancellationToken);
}

/// <summary>One attempt to prove control of a destination, with the token to issue if the proof succeeds.</summary>
/// <param name="RegistrationId">The attempt reference returned by start.</param>
/// <param name="Code">A well-formed six-digit code.</param>
/// <param name="TokenId">Identifier for the token row.</param>
/// <param name="TokenVerifier">Keyed verifier of the token. The token itself is never stored.</param>
/// <param name="AttemptedAt">The current time.</param>
public sealed record OtpAttempt(Guid RegistrationId, string Code, Guid TokenId, byte[] TokenVerifier,
    DateTimeOffset AttemptedAt);

/// <summary>The stored result of a code check.</summary>
public abstract record VerificationOutcome
{
    private VerificationOutcome() { }

    /// <summary>
    /// The code is wrong or there is no live code for the draft. A wrong guess was counted where a code exists.
    /// </summary>
    public sealed record Rejected : VerificationOutcome;

    /// <summary>The address belongs to an account. The code was consumed and no token was stored.</summary>
    public sealed record AccountExists : VerificationOutcome;

    /// <summary>
    /// The draft is now verified, or an earlier verified draft for the same address was resumed. Earlier tokens of
    /// that draft were revoked and the new token stored.
    /// </summary>
    public sealed record Verified(bool Resumed, DateTimeOffset TokenExpiresAt, DateTimeOffset DraftExpiresAt)
        : VerificationOutcome;
}
