using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.ProfilePhotos;

/// <summary>The photos of one person's profile, and the files that wait to be deleted.</summary>
public interface IProfilePhotos
{
    /// <summary>
    /// The person's photos in their order, then those that wait to replace one, then the refused ones. Null when the
    /// account may not use Discovery.
    /// </summary>
    Task<IReadOnlyList<ProfilePhoto>?> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether the person could add a photo now. Saves the work on a file that would be refused anyway.</summary>
    Task<PhotoChange> CanAddAsync(Guid userId, Guid? replaces, CancellationToken cancellationToken);

    /// <summary>
    /// Notes the key of files about to be stored, so that they are deleted later unless <see cref="AddAsync"/> follows.
    /// </summary>
    Task ReserveAsync(string storageKey, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Adds a stored photo, which then waits for its check.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="storageKey">The key it is stored under.</param>
    /// <param name="replaces">
    /// The photo it takes the place of. An approved one stays until the new one is approved too.
    /// </param>
    /// <param name="now">The time of the upload.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    Task<PhotoChange> AddAsync(Guid userId, string storageKey, Guid? replaces, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Puts the photos in a new order, which has to name each one that has a place exactly once.</summary>
    Task<PhotoChange> OrderAsync(Guid userId, IReadOnlyList<Guid> photoIds, CancellationToken cancellationToken);

    /// <summary>Takes a photo away. The profile is hidden when no approved photo with a face is left.</summary>
    Task<PhotoChange> RemoveAsync(Guid userId, Guid photoId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Forgets removed photos that no report shows, and photos refused before the given time. Returns how many. Their
    /// files are due for deletion then.
    /// </summary>
    Task<int> ForgetAsync(DateTimeOffset refusedBefore, CancellationToken cancellationToken);

    /// <summary>Keys whose files are due for deletion.</summary>
    Task<IReadOnlyList<string>> DueForDeletionAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Notes that the files of a key are gone.</summary>
    Task DeletedAsync(string storageKey, CancellationToken cancellationToken);
}

/// <summary>One of a person's own photos.</summary>
/// <param name="Id">The photo.</param>
/// <param name="StorageKey">The key of its files.</param>
/// <param name="State">Where it stands.</param>
/// <param name="ShowsFace">Whether the check found the person's face on it.</param>
/// <param name="Refusal">Why it was refused.</param>
/// <param name="Replaces">The photo whose place it takes once it is approved.</param>
/// <param name="IsMain">Whether others see it first.</param>
public sealed record ProfilePhoto(Guid Id, string StorageKey, PhotoState State, bool ShowsFace, PhotoRefusal? Refusal,
    Guid? Replaces, bool IsMain);

/// <summary>What became of a change to a person's photos.</summary>
public abstract record PhotoChange
{
    private PhotoChange() { }

    /// <summary>It is saved, or could be.</summary>
    public sealed record Done : PhotoChange;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : PhotoChange;

    /// <summary>The profile has its four photos.</summary>
    public sealed record Full : PhotoChange;

    /// <summary>A named photo is not one of the person's own, or has no place.</summary>
    public sealed record UnknownPhoto : PhotoChange;

    /// <summary>The first approved photo would not show the person's face.</summary>
    public sealed record FaceFirst : PhotoChange;
}
