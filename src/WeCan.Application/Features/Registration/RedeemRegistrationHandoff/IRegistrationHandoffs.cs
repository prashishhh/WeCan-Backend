namespace WeCan.Application.Features.Registration.RedeemRegistrationHandoff;

/// <summary>Redeems provider sign-up handoff codes, each once, in one transaction per attempt.</summary>
public interface IRegistrationHandoffs
{
    /// <summary>
    /// Ends a live code whose PKCE challenge the verifier matches, revokes the draft's earlier registration tokens and
    /// issues the new one. A code with a wrong verifier is ended too, so it cannot be tried again.
    /// </summary>
    Task<HandoffOutcome> RedeemAsync(HandoffAttempt attempt, CancellationToken cancellationToken);
}

/// <summary>One redemption attempt.</summary>
/// <param name="HandoffVerifier">The keyed verifier of the code.</param>
/// <param name="CodeVerifier">The PKCE verifier, checked against the stored S256 challenge.</param>
/// <param name="TokenId">The identifier for the new registration token.</param>
/// <param name="TokenVerifier">The keyed verifier stored in place of the new registration token.</param>
/// <param name="AttemptedAt">When the attempt was made.</param>
public sealed record HandoffAttempt(byte[] HandoffVerifier, string CodeVerifier, Guid TokenId, byte[] TokenVerifier,
    DateTimeOffset AttemptedAt)
{
    /// <summary>Keeps the PKCE verifier out of any log line that formats the attempt.</summary>
    public override string ToString() => nameof(HandoffAttempt);
}

/// <summary>The outcome of a redemption attempt.</summary>
public abstract record HandoffOutcome
{
    private HandoffOutcome() { }

    /// <summary>The token was issued.</summary>
    public sealed record Redeemed(DateTimeOffset TokenExpiresAt, DateTimeOffset DraftExpiresAt) : HandoffOutcome;

    /// <summary>Nothing was issued.</summary>
    public sealed record Rejected : HandoffOutcome;
}
