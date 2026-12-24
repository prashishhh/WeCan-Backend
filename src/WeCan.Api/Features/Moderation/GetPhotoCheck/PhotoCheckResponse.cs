using WeCan.Application.Features.Moderation.GetPhotoCheck;

namespace WeCan.Api.Features.Moderation.GetPhotoCheck;

/// <summary>A photo to check.</summary>
/// <param name="Person">Whose it is.</param>
/// <param name="Photo">The photo.</param>
/// <param name="Replaces">The photo it would replace, or null.</param>
/// <param name="UploadedAt">Since when it waits, in UTC.</param>
/// <param name="Others">The person's other photos that wait or are approved, to compare the face with.</param>
public sealed record PhotoCheckResponse(ReviewedPersonResponse Person, ReviewedPhotoResponse Photo, Guid? Replaces,
    DateTimeOffset UploadedAt, IReadOnlyList<ReviewedPhotoResponse> Others)
{
    internal static PhotoCheckResponse From(GetPhotoCheckResult.Found found) => new(
        ReviewedPersonResponse.From(found.Check.Person), ReviewedPhotoResponse.From(found.Photo),
        found.Check.Replaces, found.Check.UploadedAt, [.. found.Others.Select(ReviewedPhotoResponse.From)]);
}
