using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;

namespace WeCan.Application.Features.Login.StartPasswordReset;

/// <summary>The outcome of asking for a password reset code.</summary>
public abstract record StartPasswordResetResult
{
    private StartPasswordResetResult() { }

    /// <summary>
    /// The request was accepted. The same answer is given whether or not an account has the contact, and a code is
    /// sent only when one does.
    /// </summary>
    /// <param name="ResetId">The identifier to send back with the code.</param>
    /// <param name="MaskedDestination">The typed contact, partly hidden.</param>
    /// <param name="Channel">How a code is delivered for this kind of contact.</param>
    /// <param name="CodeExpiresIn">How long a code works.</param>
    /// <param name="ResendAvailableIn">How long until another code may be requested.</param>
    public sealed record Accepted(Guid ResetId, string MaskedDestination, DeliveryChannel Channel,
        TimeSpan CodeExpiresIn, TimeSpan ResendAvailableIn) : StartPasswordResetResult;

    /// <summary>The contact is not a usable email address or international mobile number.</summary>
    public sealed record Invalid : StartPasswordResetResult;

    /// <summary>Too many codes were sent to this contact recently. Counted the same with or without an account.</summary>
    /// <param name="RetryAfter">How long to wait.</param>
    public sealed record RateLimited(TimeSpan RetryAfter) : StartPasswordResetResult;

    /// <summary>
    /// Codes cannot be sent to this kind of contact at all, such as phone numbers while WhatsApp is not configured.
    /// Depends only on the server's settings, never on the account.
    /// </summary>
    public sealed record DeliveryUnavailable : StartPasswordResetResult;
}
