using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration;

/// <summary>The outcome of sending a verification code by start or resend. Contains no HTTP types.</summary>
public abstract record SendCodeResult
{
    private SendCodeResult() { }

    /// <summary>The challenge is stored and the provider accepted the code for delivery.</summary>
    public sealed record Accepted(Guid RegistrationId, string MaskedDestination, DeliveryChannel Channel,
        TimeSpan CodeExpiresIn, TimeSpan ResendAvailableIn) : SendCodeResult;

    /// <summary>The input is malformed or the method is not supported. Nothing was stored.</summary>
    public sealed record Invalid : SendCodeResult;

    /// <summary>
    /// The draft is unknown, expired or already verified, so it accepts no more codes. The client starts again.
    /// </summary>
    public sealed record RegistrationExpired : SendCodeResult;

    /// <summary>The destination reached a send limit. Nothing was stored or sent.</summary>
    public sealed record RateLimited(TimeSpan RetryAfter) : SendCodeResult;

    /// <summary>No code could be delivered. Any stored challenge still counts toward the send limits.</summary>
    public sealed record DeliveryUnavailable : SendCodeResult;

    /// <summary>The idempotency key was already used for a different request. Nothing was sent.</summary>
    public sealed record KeyReused : SendCodeResult;

    /// <summary>A request with the same idempotency key is still running. Nothing was sent.</summary>
    public sealed record InProgress : SendCodeResult;
}
