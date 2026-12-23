namespace WeCan.Domain.Features.Registration;

/// <summary>Rules for unfinished registrations.</summary>
public static class PendingRegistration
{
    /// <summary>A draft lives 24 hours from its first accepted start and is never extended.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
}
