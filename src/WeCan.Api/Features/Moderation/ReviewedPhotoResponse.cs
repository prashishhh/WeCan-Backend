using WeCan.Api.Features.Media;
using WeCan.Application.Features.Moderation.Photos;

namespace WeCan.Api.Features.Moderation;

/// <summary>A photo as staff see it.</summary>
/// <param name="Id">The photo.</param>
/// <param name="State">waiting, approved, refused or removed.</param>
/// <param name="ShowsFace">Whether the check found the person's face on it.</param>
/// <param name="Links">Where to open it.</param>
public sealed record ReviewedPhotoResponse(Guid Id, string State, bool ShowsFace, PhotoLinksResponse Links)
{
    internal static ReviewedPhotoResponse From(ReviewedPhoto photo) =>
        new(photo.Id, photo.StateCode, photo.ShowsFace, PhotoLinksResponse.From(photo.Links));
}
