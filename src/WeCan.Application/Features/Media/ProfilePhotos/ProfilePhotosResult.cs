namespace WeCan.Application.Features.Media.ProfilePhotos;

/// <summary>
/// The outcome of reading or changing the caller's photos. The operations share it, because the app handles their
/// answers in the same way. Contains no HTTP types.
/// </summary>
public abstract record ProfilePhotosResult
{
    private ProfilePhotosResult() { }

    /// <summary>All photos of the caller, after the change if there was one.</summary>
    public sealed record Listed(IReadOnlyList<ProfilePhotoView> Photos) : ProfilePhotosResult;

    /// <summary>The file is not a whole JPEG, PNG or WebP picture.</summary>
    public sealed record NotReadable : ProfilePhotosResult;

    /// <summary>The picture is too small to be clear.</summary>
    public sealed record TooSmall : ProfilePhotosResult;

    /// <summary>The file or the picture is too large.</summary>
    public sealed record TooLarge : ProfilePhotosResult;

    /// <summary>The profile has its four photos.</summary>
    public sealed record Full : ProfilePhotosResult;

    /// <summary>A named photo is not one of the caller's own.</summary>
    public sealed record NotFound : ProfilePhotosResult;

    /// <summary>The order does not name each photo exactly once.</summary>
    public sealed record InvalidOrder : ProfilePhotosResult;

    /// <summary>The first approved photo has to show the person's face.</summary>
    public sealed record FaceFirst : ProfilePhotosResult;

    /// <summary>Too many uploads today.</summary>
    public sealed record LimitReached(TimeSpan RetryAfter) : ProfilePhotosResult;

    /// <summary>Photos cannot be stored at the moment.</summary>
    public sealed record StorageUnavailable : ProfilePhotosResult;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : ProfilePhotosResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ProfilePhotosResult;
}
