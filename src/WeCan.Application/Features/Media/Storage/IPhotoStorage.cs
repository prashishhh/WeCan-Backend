using WeCan.Application.Features.Media.Images;

namespace WeCan.Application.Features.Media.Storage;

/// <summary>Keeps the files of photos, each under a random key. Nothing in it is public (decision C34).</summary>
public interface IPhotoStorage
{
    /// <summary>Whether a storage is set up. Without one no photo can be added.</summary>
    bool IsAvailable { get; }

    /// <summary>Stores both sizes. Returns false when the storage did not take them.</summary>
    Task<bool> SaveAsync(string storageKey, ProcessedPhoto photo, CancellationToken cancellationToken);

    /// <summary>Deletes both sizes. Deleting what is not there succeeds. Returns false when the storage refused.</summary>
    Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken);

    /// <summary>
    /// Addresses that open the photo for a short time without signing in. They are given only to somebody who may see
    /// the photo at this moment.
    /// </summary>
    PhotoLinks Links(string storageKey);
}

/// <summary>Where a photo can be opened for a short time.</summary>
/// <param name="Small">The size for lists.</param>
/// <param name="Large">The size for a photo on its own.</param>
/// <param name="ExpiresAt">Until when both work.</param>
public sealed record PhotoLinks(Uri Small, Uri Large, DateTimeOffset ExpiresAt);
