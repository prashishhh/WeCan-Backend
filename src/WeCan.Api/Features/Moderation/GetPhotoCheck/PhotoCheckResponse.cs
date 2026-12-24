using WeCan.Application.Features.Moderation.GetPhotoCheck;

namespace WeCan.Api.Features.Moderation.GetPhotoCheck;

/// <summary>A photo to check.</summary>
/// <param name="Person">Whose it is.</param>
/// <param name="Photo">The photo.</param>
/// <param name="Replaces">The photo it would replace, or null.</param>
/// <param name="UploadedAt">Since when it waits, in UTC.</param>
/// <param name="Purpose">profile, event_cover or community_cover.</param>
/// <param name="Cover">The event or community that it is the cover of, or null for a profile photo.</param>
/// <param name="Others">
/// The person's other profile photos that wait or are approved, to compare the face with. Empty for a cover.
/// </param>
public sealed record PhotoCheckResponse(ReviewedPersonResponse Person, ReviewedPhotoResponse Photo, Guid? Replaces,
    DateTimeOffset UploadedAt, string Purpose, CoveredItemResponse? Cover,
    IReadOnlyList<ReviewedPhotoResponse> Others)
{
    internal static PhotoCheckResponse From(GetPhotoCheckResult.Found found) => new(
        ReviewedPersonResponse.From(found.Check.Person), ReviewedPhotoResponse.From(found.Photo),
        found.Check.Replaces, found.Check.UploadedAt, found.Check.PurposeCode,
        found.Check.Cover is { } cover ? new CoveredItemResponse(cover.Id, cover.Title) : null,
        [.. found.Others.Select(ReviewedPhotoResponse.From)]);
}

/// <summary>The event or community that a cover belongs to.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Title">Its title or name.</param>
public sealed record CoveredItemResponse(Guid Id, string Title);
