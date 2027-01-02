namespace WeCan.Application.Features.Registration;

/// <summary>Keyed one-way verifiers. The key stays in Infrastructure and never reaches the database.</summary>
public interface IVerificationHasher
{
    /// <summary>Returns the verifier used to count sends to a destination without storing it.</summary>
    byte[] DestinationKey(string lookupKey);

    /// <summary>Returns the verifier stored in place of a code, bound to its challenge.</summary>
    byte[] CodeVerifier(Guid challengeId, string code);

    /// <summary>Returns the verifier stored in place of a registration token.</summary>
    byte[] TokenVerifier(string token);

    /// <summary>Returns the verifier stored in place of a password reset token.</summary>
    byte[] PasswordResetTokenVerifier(string token);

    /// <summary>Returns the verifier stored in place of a Google or Apple sign-in ticket.</summary>
    byte[] ExternalTicketVerifier(string ticket);

    /// <summary>Returns the verifier stored in place of a provider sign-up handoff code.</summary>
    byte[] HandoffVerifier(string code);

    /// <summary>Returns the verifier stored in place of an offer to link a provider identity to an account.</summary>
    byte[] LinkOfferVerifier(string offer);

    /// <summary>Returns the verifier stored in place of the value that opens the page to confirm a session.</summary>
    byte[] SessionConfirmationVerifier(string confirmation);

    /// <summary>Returns the verifier stored in place of the code that page sends back to the app.</summary>
    byte[] ConfirmationCodeVerifier(string code);

    /// <summary>Returns the verifier stored in place of a staff member's bearer.</summary>
    byte[] StaffSessionVerifier(string token);

    /// <summary>Returns the verifier stored in place of the secret in a staff invitation.</summary>
    byte[] StaffInvitationVerifier(string token);

    /// <summary>Returns the verifier stored in place of an idempotency key, bound to its operation.</summary>
    byte[] IdempotencyKey(string operation, string key);

    /// <summary>
    /// Returns a verifier of the meaningful request content, used to detect a key reused for a different request.
    /// </summary>
    byte[] RequestFingerprint(string operation, string request);

    /// <summary>
    /// Returns the verifier stored in place of a rate-limit partition, such as a client address or an installation
    /// id, bound to its limit. The raw value is never stored.
    /// </summary>
    byte[] RateLimitKey(string limit, string partition);
}
