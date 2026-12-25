using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Moderation.Photos;

/// <summary>A photo that staff can open.</summary>
/// <param name="Id">The photo.</param>
/// <param name="StateCode">The stable code of its state.</param>
/// <param name="ShowsFace">Whether the check found the person's face on it.</param>
/// <param name="Links">Where to open it.</param>
public sealed record ReviewedPhoto(Guid Id, string StateCode, bool ShowsFace, PhotoLinks Links)
{
    /// <summary>Adds the addresses.</summary>
    internal static ReviewedPhoto From(StoredPhoto photo, IPhotoStorage storage) =>
        new(photo.Id, PhotoRules.Code(photo.State), photo.ShowsFace, storage.Links(photo.StorageKey));

    /// <summary>Adds the addresses.</summary>
    internal static IReadOnlyList<ReviewedPhoto> From(IEnumerable<StoredPhoto> photos, IPhotoStorage storage) =>
        [.. photos.Select(photo => From(photo, storage))];
}
