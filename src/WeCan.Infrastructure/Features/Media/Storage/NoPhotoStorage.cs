using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Infrastructure.Features.Media.Storage;

/// <summary>The answer while no storage is set up: photos cannot be added, and none exists that could be opened.</summary>
internal sealed class NoPhotoStorage : IPhotoStorage, IStoredPhotoFiles
{
    public bool IsAvailable => false;

    public Task<bool> SaveAsync(string storageKey, ProcessedPhoto photo, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken) => Task.FromResult(false);

    public PhotoLinks Links(string storageKey) =>
        throw new InvalidOperationException("Configure the photo storage before showing photos.");

    public Task<byte[]?> OpenAsync(string storageKey, PhotoSize size, long expires, string? signature,
        CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
}
