namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>Persists new registration drafts while enforcing per-destination send limits.</summary>
public interface IRegistrationDrafts
{
    /// <summary>
    /// Atomically checks the destination's send quota, then stores the draft, its challenge and the send.
    /// Returns null when stored, or the wait before another code may be sent.
    /// </summary>
    Task<TimeSpan?> TryCreateAsync(NewRegistration registration, CancellationToken cancellationToken);
}
