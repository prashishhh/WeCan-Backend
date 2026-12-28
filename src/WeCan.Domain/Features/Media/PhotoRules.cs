namespace WeCan.Domain.Features.Media;

/// <summary>Limits, times and codes of photos.</summary>
public static class PhotoRules
{
    /// <summary>A profile has at most this many photos (decision C35).</summary>
    public const int PerProfile = 4;

    /// <summary>The largest file that is accepted, in bytes.</summary>
    public const int MaxFileBytes = 10 * 1024 * 1024;

    /// <summary>The most pixels a picture may have, so that a small file cannot ask for a huge amount of memory.</summary>
    public const long MaxPixels = 50_000_000;

    /// <summary>The shortest side a picture needs, in pixels. A smaller one is unclear on every phone.</summary>
    public const int MinSide = 400;

    /// <summary>The longest side of the large size, in pixels.</summary>
    public const int LargeSide = 1440;

    /// <summary>The longest side of the small size, in pixels.</summary>
    public const int SmallSide = 480;

    /// <summary>Uploads of one account in <see cref="UploadWindow"/>, the refused ones included.</summary>
    public const int UploadsPerWindow = 10;

    /// <summary>
    /// Uploads of one member of the team in <see cref="UploadWindow"/>. It is higher, because the team fills whole lists.
    /// </summary>
    public const int TeamUploadsPerWindow = 100;

    /// <summary>The window of <see cref="UploadsPerWindow"/>.</summary>
    public static readonly TimeSpan UploadWindow = TimeSpan.FromDays(1);

    /// <summary>How long the address of a photo works. The app asks again for a new one.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(1);

    /// <summary>How long an upload may take before its files count as left behind.</summary>
    public static readonly TimeSpan UploadLifetime = TimeSpan.FromHours(1);

    /// <summary>How long a refused photo stays for its owner to see.</summary>
    public static readonly TimeSpan RefusedKeptFor = TimeSpan.FromDays(30);

    /// <summary>The stable code of a state.</summary>
    public static string Code(PhotoState state) => state switch
    {
        PhotoState.Waiting => "waiting",
        PhotoState.Approved => "approved",
        PhotoState.Refused => "refused",
        PhotoState.Removed => "removed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown photo state.")
    };

    /// <summary>The stable code of a purpose.</summary>
    public static string Code(PhotoPurpose purpose) => purpose switch
    {
        PhotoPurpose.Profile => "profile",
        PhotoPurpose.EventCover => "event_cover",
        PhotoPurpose.CommunityCover => "community_cover",
        _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unknown photo purpose.")
    };

    /// <summary>
    /// Whether a picture for this purpose can be refused for this reason. A cover does not have to show a person.
    /// </summary>
    public static bool Fits(PhotoRefusal refusal, PhotoPurpose purpose) =>
        purpose is PhotoPurpose.Profile || refusal is not PhotoRefusal.NotYourself;

    /// <summary>The stable code of a refusal.</summary>
    public static string Code(PhotoRefusal refusal) => refusal switch
    {
        PhotoRefusal.NotYourself => "not_yourself",
        PhotoRefusal.Unclear => "unclear",
        PhotoRefusal.Objectionable => "objectionable",
        PhotoRefusal.ContactDetails => "contact_details",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "Unknown photo refusal.")
    };

    /// <summary>The refusal with exactly this code, or null.</summary>
    public static PhotoRefusal? Refusal(string? code) => code switch
    {
        "not_yourself" => PhotoRefusal.NotYourself,
        "unclear" => PhotoRefusal.Unclear,
        "objectionable" => PhotoRefusal.Objectionable,
        "contact_details" => PhotoRefusal.ContactDetails,
        _ => null
    };

    /// <summary>The stable code of a size, which is also the name of its file.</summary>
    public static string Code(PhotoSize size) => size switch
    {
        PhotoSize.Small => "small",
        PhotoSize.Large => "large",
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown photo size.")
    };

    /// <summary>The size with exactly this code, or null.</summary>
    public static PhotoSize? Size(string? code) => code switch
    {
        "small" => PhotoSize.Small,
        "large" => PhotoSize.Large,
        _ => null
    };
}
