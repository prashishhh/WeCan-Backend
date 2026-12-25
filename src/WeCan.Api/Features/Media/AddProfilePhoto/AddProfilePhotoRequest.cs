namespace WeCan.Api.Features.Media.AddProfilePhoto;

/// <summary>A picture sent as multipart/form-data.</summary>
public sealed class AddProfilePhotoRequest
{
    /// <summary>The most bytes of a request: a file of 10 MB and room for the form around it.</summary>
    internal const int MaxBytes = 11 * 1024 * 1024;

    /// <summary>A JPEG, PNG or WebP file of at most 10 MB. Its name and type are ignored; its content decides.</summary>
    public IFormFile? File { get; init; }

    /// <summary>One of the caller's photos whose place the new one takes, or empty.</summary>
    public Guid? Replaces { get; init; }
}
