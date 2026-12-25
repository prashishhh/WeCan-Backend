using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.OpenStoredPhoto;

/// <summary>Opens a photo by its signed address while photos are kept in a folder for development.</summary>
public sealed class OpenStoredPhotoHandler(IStoredPhotoFiles files)
{
    /// <summary>Runs the operation. Returns null when there is nothing to open.</summary>
    public async Task<byte[]?> HandleAsync(string storageKey, string size, long expires, string? signature,
        CancellationToken cancellationToken) => PhotoRules.Size(size) is { } known
            ? await files.OpenAsync(storageKey, known, expires, signature, cancellationToken) : null;
}
