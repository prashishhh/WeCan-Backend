namespace WeCan.Application.Features.Media.Uploads;

/// <summary>What became of an uploaded file.</summary>
public abstract record PhotoUploadResult
{
    private PhotoUploadResult() { }

    /// <summary>It is stored. Its files are deleted within the hour unless a picture is saved with the key.</summary>
    /// <param name="StorageKey">The key of its files.</param>
    public sealed record Stored(string StorageKey) : PhotoUploadResult;

    /// <summary>The file is not a whole JPEG, PNG or WebP picture.</summary>
    public sealed record NotReadable : PhotoUploadResult;

    /// <summary>The picture is too small to be clear.</summary>
    public sealed record TooSmall : PhotoUploadResult;

    /// <summary>The file or the picture is too large.</summary>
    public sealed record TooLarge : PhotoUploadResult;

    /// <summary>Too many uploads today.</summary>
    /// <param name="RetryAfter">How long until the next one is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : PhotoUploadResult;

    /// <summary>Pictures cannot be stored at the moment.</summary>
    public sealed record Unavailable : PhotoUploadResult;
}
