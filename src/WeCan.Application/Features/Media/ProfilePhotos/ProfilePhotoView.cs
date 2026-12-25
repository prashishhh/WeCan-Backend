using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.ProfilePhotos;

/// <summary>One of the caller's own photos, ready to be shown.</summary>
/// <param name="Id">The photo.</param>
/// <param name="State">The code of its state.</param>
/// <param name="IsMain">Whether others see it first.</param>
/// <param name="ShowsFace">Whether the check found the person's face on it. False while it waits.</param>
/// <param name="Refusal">The code of why it was refused.</param>
/// <param name="Replaces">The photo whose place it takes once it is approved.</param>
/// <param name="Links">Where to open it.</param>
public sealed record ProfilePhotoView(Guid Id, string State, bool IsMain, bool ShowsFace, string? Refusal,
    Guid? Replaces, PhotoLinks Links)
{
    /// <summary>Describes stored photos.</summary>
    internal static IReadOnlyList<ProfilePhotoView> From(IEnumerable<ProfilePhoto> photos, IPhotoStorage storage) =>
        [.. photos.Select(photo => new ProfilePhotoView(photo.Id, PhotoRules.Code(photo.State), photo.IsMain,
            photo.ShowsFace, photo.Refusal is { } refusal ? PhotoRules.Code(refusal) : null, photo.Replaces,
            storage.Links(photo.StorageKey)))];
}
