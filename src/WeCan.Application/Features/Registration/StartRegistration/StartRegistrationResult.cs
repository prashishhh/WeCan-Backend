namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>The outcome of a registration start. Contains no HTTP types.</summary>
public abstract record StartRegistrationResult
{
    private StartRegistrationResult() { }

    /// <summary>The draft is stored and the provider accepted the code for delivery.</summary>
    public sealed record Accepted(Guid RegistrationId, string MaskedDestination, TimeSpan CodeExpiresIn,
        TimeSpan ResendAvailableIn) : StartRegistrationResult;

    /// <summary>The input is malformed or the method is not supported. Nothing was stored.</summary>
    public sealed record Invalid : StartRegistrationResult;

    /// <summary>The destination reached a send limit. Nothing was stored or sent.</summary>
    public sealed record RateLimited(TimeSpan RetryAfter) : StartRegistrationResult;

    /// <summary>No code could be delivered. Any stored draft still counts toward the send limits.</summary>
    public sealed record DeliveryUnavailable : StartRegistrationResult;
}
