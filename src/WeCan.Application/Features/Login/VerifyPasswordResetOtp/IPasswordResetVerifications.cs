namespace WeCan.Application.Features.Login.VerifyPasswordResetOtp;

/// <summary>Checks reset codes and issues reset tokens.</summary>
public interface IPasswordResetVerifications
{
    /// <summary>
    /// Checks the code of a live reset request of an active account, under a lock on the request, so of two
    /// concurrent attempts only one can use a code. A wrong guess is counted, and the guess that reaches the limit
    /// ends the code. A right code ends it too, ends the account's earlier reset tokens and stores the new one.
    /// </summary>
    /// <returns>True when the code was right and the token stored.</returns>
    Task<bool> VerifyAsync(ResetCodeAttempt attempt, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a live reset token without setting a password and returns its account, for the account page, or returns null.
    /// </summary>
    Task<Guid?> UseTokenAsync(byte[] tokenVerifier, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>One attempt at a reset code, with the token to issue if it is right.</summary>
/// <param name="ResetId">The reset request.</param>
/// <param name="CodeVerifier">The keyed verifier of the typed code, bound to the request.</param>
/// <param name="TokenId">The identifier of the token to issue.</param>
/// <param name="TokenVerifier">The keyed verifier stored in place of the token.</param>
/// <param name="AttemptedAt">When the attempt was made.</param>
/// <param name="TokenExpiresAt">When the token would stop working.</param>
public sealed record ResetCodeAttempt(Guid ResetId, byte[] CodeVerifier, Guid TokenId, byte[] TokenVerifier,
    DateTimeOffset AttemptedAt, DateTimeOffset TokenExpiresAt);
