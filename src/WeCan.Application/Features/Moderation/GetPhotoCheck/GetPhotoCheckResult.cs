using WeCan.Application.Features.Moderation.Photos;

namespace WeCan.Application.Features.Moderation.GetPhotoCheck;

/// <summary>The outcome of opening a photo to check. Contains no HTTP types.</summary>
public abstract record GetPhotoCheckResult
{
    private GetPhotoCheckResult() { }

    /// <summary>The photo, and the person's others to compare it with.</summary>
    public sealed record Found(PhotoCheck Check, ReviewedPhoto Photo, IReadOnlyList<ReviewedPhoto> Others)
        : GetPhotoCheckResult;

    /// <summary>There is no such photo, or somebody else on the team has to look at it.</summary>
    public sealed record NotFound : GetPhotoCheckResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetPhotoCheckResult;
}
