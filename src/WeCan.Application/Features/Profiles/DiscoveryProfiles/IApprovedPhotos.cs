namespace WeCan.Application.Features.Profiles.DiscoveryProfiles;

/// <summary>
/// Whether a person has a profile photo that staff approved. A profile needs one before others can see it (decisions
/// C6 and C7).
/// </summary>
public interface IApprovedPhotos
{
    /// <summary>Whether the account has at least one approved profile photo.</summary>
    Task<bool> AnyAsync(Guid userId, CancellationToken cancellationToken);
}
