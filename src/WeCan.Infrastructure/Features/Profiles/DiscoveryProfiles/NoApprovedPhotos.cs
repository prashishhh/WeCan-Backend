using WeCan.Application.Features.Profiles.DiscoveryProfiles;

namespace WeCan.Infrastructure.Features.Profiles.DiscoveryProfiles;

/// <summary>
/// The answer until photos and their staff check exist (step D6): nobody has an approved photo, so nobody can appear.
/// </summary>
internal sealed class NoApprovedPhotos : IApprovedPhotos
{
    public Task<bool> AnyAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(false);
}
