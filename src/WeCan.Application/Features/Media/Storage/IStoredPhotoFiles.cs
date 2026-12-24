using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.Storage;

/// <summary>
/// Opens the addresses that a storage in a local folder gives out. Only development uses one: Cloudflare serves its
/// photos itself.
/// </summary>
public interface IStoredPhotoFiles
{
    /// <summary>The JPEG file, or null when the address is not one of ours, has expired or no folder is used.</summary>
    /// <param name="storageKey">The key in the address.</param>
    /// <param name="size">The size in the address.</param>
    /// <param name="expires">When the address ends, in seconds since 1970.</param>
    /// <param name="signature">The signature in the address.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    Task<byte[]?> OpenAsync(string storageKey, PhotoSize size, long expires, string? signature,
        CancellationToken cancellationToken);
}
