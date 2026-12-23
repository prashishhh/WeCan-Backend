namespace WeCan.Application.Features.Registration.StartRegistration;

public abstract record StartRegistrationResult
{
    private StartRegistrationResult() { }

    public sealed record Accepted(Guid RegistrationId, string MaskedDestination, TimeSpan CodeExpiresIn,
        TimeSpan ResendAvailableIn) : StartRegistrationResult;
    public sealed record Invalid : StartRegistrationResult;
    public sealed record RateLimited(TimeSpan RetryAfter) : StartRegistrationResult;
    public sealed record DeliveryUnavailable : StartRegistrationResult;
}
