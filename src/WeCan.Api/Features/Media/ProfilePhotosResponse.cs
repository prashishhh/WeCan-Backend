using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.Storage;

namespace WeCan.Api.Features.Media;

/// <summary>The caller's own photos.</summary>
/// <param name="Photos">
/// Those with a place in their order, then those that wait to replace one, then those refused in the last 30 days.
/// </param>
public sealed record ProfilePhotosResponse(IReadOnlyList<ProfilePhotoResponse> Photos)
{
    internal static ProfilePhotosResponse From(IReadOnlyList<ProfilePhotoView> photos) =>
        new([.. photos.Select(photo => new ProfilePhotoResponse(photo.Id, photo.State, photo.IsMain, photo.ShowsFace,
            photo.Refusal, photo.Replaces, PhotoLinksResponse.From(photo.Links)))]);
}

/// <summary>One of the caller's own photos.</summary>
/// <param name="Id">The photo.</param>
/// <param name="State">waiting, approved or refused. Others see approved ones only.</param>
/// <param name="IsMain">True for the photo that others see first.</param>
/// <param name="ShowsFace">Whether the check found the person's face on it. Always false while it waits.</param>
/// <param name="Refusal">Why it was refused: not_yourself, unclear, objectionable or contact_details, or null.</param>
/// <param name="Replaces">The photo whose place it takes once it is approved, or null.</param>
/// <param name="Links">Where to open it.</param>
public sealed record ProfilePhotoResponse(Guid Id, string State, bool IsMain, bool ShowsFace, string? Refusal,
    Guid? Replaces, PhotoLinksResponse Links);

/// <summary>Where a photo can be opened. The addresses need no sign-in and stop working, so they are not stored.</summary>
/// <param name="Small">A JPEG of at most 480 pixels a side, for lists.</param>
/// <param name="Large">A JPEG of at most 1440 pixels a side.</param>
/// <param name="ExpiresAt">When both stop working, in UTC. Read the photo's owner again for new ones.</param>
public sealed record PhotoLinksResponse(Uri Small, Uri Large, DateTimeOffset ExpiresAt)
{
    internal static PhotoLinksResponse From(PhotoLinks links) => new(links.Small, links.Large, links.ExpiresAt);
}
