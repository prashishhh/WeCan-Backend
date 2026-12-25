using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Infrastructure.Features.Media.Storage;

/// <summary>Photos in a folder of the developer's computer, so that no Cloudflare account is needed to try the app.</summary>
/// <remarks>
/// Its addresses are signed and end like those of Cloudflare, so the app sees no difference. The key is made at each
/// start, and the addresses end with it. Production refuses this storage at startup.
/// </remarks>
internal sealed partial class FolderPhotoStorage(string folder, Uri origin, TimeProvider clock)
    : IPhotoStorage, IStoredPhotoFiles
{
    private readonly byte[] key = RandomNumberGenerator.GetBytes(32);

    public bool IsAvailable => true;

    public async Task<bool> SaveAsync(string storageKey, ProcessedPhoto photo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Place(storageKey, PhotoSize.Small), photo.Small, cancellationToken);
        await File.WriteAllBytesAsync(Place(storageKey, PhotoSize.Large), photo.Large, cancellationToken);
        return true;
    }

    public Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        if (Directory.Exists(folder))
        {
            File.Delete(Place(storageKey, PhotoSize.Small));
            File.Delete(Place(storageKey, PhotoSize.Large));
        }

        return Task.FromResult(true);
    }

    public PhotoLinks Links(string storageKey)
    {
        var expiresAt = clock.GetUtcNow() + PhotoRules.LinkLifetime;
        var expires = expiresAt.ToUnixTimeSeconds();
        return new PhotoLinks(Link(PhotoSize.Small), Link(PhotoSize.Large), expiresAt);

        Uri Link(PhotoSize size) => new(origin, string.Create(CultureInfo.InvariantCulture,
            $"/api/v1/media/{storageKey}/{PhotoRules.Code(size)}?expires={expires}&signature={Convert.ToHexStringLower(Sign(storageKey, size, expires))}"));
    }

    public async Task<byte[]?> OpenAsync(string storageKey, PhotoSize size, long expires, string? signature,
        CancellationToken cancellationToken)
    {
        // The signature covers the key, so a made-up name never reaches the file system.
        if (signature is not { Length: 64 } || !signature.All(char.IsAsciiHexDigit)
            || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(signature),
                Sign(storageKey, size, expires))
            || expires <= clock.GetUtcNow().ToUnixTimeSeconds())
        {
            return null;
        }

        var place = Place(storageKey, size);
        return File.Exists(place) ? await File.ReadAllBytesAsync(place, cancellationToken) : null;
    }

    private byte[] Sign(string storageKey, PhotoSize size, long expires) => HMACSHA256.HashData(key,
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{storageKey}/{PhotoRules.Code(size)}/{expires}")));

    private string Place(string storageKey, PhotoSize size) => KeyPattern().IsMatch(storageKey)
        ? Path.Combine(folder, $"{storageKey}-{PhotoRules.Code(size)}.jpg")
        : throw new ArgumentException("Not a storage key.", nameof(storageKey));

    [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex KeyPattern();
}
