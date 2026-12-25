namespace WeCan.Application.Features.Media.Images;

/// <summary>
/// Turns an uploaded file into two new pictures. Nothing of the file itself is kept, so its place, time, camera and any
/// hidden content are gone.
/// </summary>
public interface IPhotoProcessor
{
    /// <summary>Reads, checks and redraws a file. The real content decides what it is, never its name or type.</summary>
    Task<PhotoProcessing> ProcessAsync(IUploadedFile file, CancellationToken cancellationToken);
}

/// <summary>Both sizes of a photo, as JPEG.</summary>
/// <param name="Small">The size for lists.</param>
/// <param name="Large">The size for a photo on its own.</param>
public sealed record ProcessedPhoto(ReadOnlyMemory<byte> Small, ReadOnlyMemory<byte> Large);

/// <summary>What became of a file.</summary>
public abstract record PhotoProcessing
{
    private PhotoProcessing() { }

    /// <summary>The photo is ready to be stored.</summary>
    public sealed record Ready(ProcessedPhoto Photo) : PhotoProcessing;

    /// <summary>The file is not a whole JPEG, PNG or WebP picture.</summary>
    public sealed record NotReadable : PhotoProcessing;

    /// <summary>One side is shorter than the least.</summary>
    public sealed record TooSmall : PhotoProcessing;

    /// <summary>The file or the picture is larger than the most.</summary>
    public sealed record TooLarge : PhotoProcessing;
}
