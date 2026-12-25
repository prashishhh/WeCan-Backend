using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.ProfilePhotos;

/// <summary>Deletes the files of photos that nobody may see any more, and of uploads that broke off.</summary>
/// <remarks>A file that the storage does not delete now stays noted and is tried again on the next run.</remarks>
public sealed class PhotoCleanup(IProfilePhotos photos, IPhotoStorage storage, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "photos";

    /// <inheritdoc />
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var changed = await photos.ForgetAsync(clock.GetUtcNow() - PhotoRules.RefusedKeptFor, cancellationToken);
        if (!storage.IsAvailable)
        {
            return changed;
        }

        foreach (var key in await photos.DueForDeletionAsync(clock.GetUtcNow(), cancellationToken))
        {
            if (await storage.DeleteAsync(key, cancellationToken))
            {
                await photos.DeletedAsync(key, cancellationToken);
                changed++;
            }
        }

        return changed;
    }
}
