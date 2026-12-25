using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Moderation.Photos;

/// <summary>
/// The check of photos by staff (decision C7). An automatic check can later make the same decisions through it, with
/// staff for the doubtful ones.
/// </summary>
public interface IPhotoChecks
{
    /// <summary>A photo with its person, or null when there is none or somebody else has to look at it.</summary>
    Task<PhotoCheck?> FindAsync(Guid staffId, Guid photoId, CancellationToken cancellationToken);

    /// <summary>Lets others see a waiting photo. One that it replaces is taken away, as is the earlier cover.</summary>
    /// <param name="photoId">The photo.</param>
    /// <param name="showsFace">
    /// Whether it shows the person's own face, so that it can come first (decision C38). Means nothing for a cover.
    /// </param>
    /// <param name="decision">Who and when.</param>
    /// <param name="cancellationToken">Cancels the decision before it commits.</param>
    Task<DecisionOutcome> ApproveAsync(Guid photoId, bool showsFace, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Refuses a waiting photo. Nobody else ever saw it.</summary>
    Task<DecisionOutcome> RefuseAsync(Guid photoId, PhotoRefusal refusal, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Takes an approved photo away and closes the case that this answers.</summary>
    Task<DecisionOutcome> RemoveAsync(Guid photoId, Guid? caseId, ReportReason rule, StaffDecision decision,
        CancellationToken cancellationToken);
}

/// <summary>A photo as the store keeps it.</summary>
/// <param name="Id">The photo.</param>
/// <param name="StorageKey">The key of its files.</param>
/// <param name="State">Where it stands.</param>
/// <param name="ShowsFace">Whether the check found the person's face on it.</param>
public sealed record StoredPhoto(Guid Id, string StorageKey, PhotoState State, bool ShowsFace);

/// <summary>A photo to check.</summary>
/// <param name="Person">Whose it is.</param>
/// <param name="Photo">The photo.</param>
/// <param name="Replaces">The photo whose place it would take, or null.</param>
/// <param name="UploadedAt">Since when it waits.</param>
/// <param name="Purpose">What it is for.</param>
/// <param name="Cover">What it is the cover of, or null for a profile photo.</param>
/// <param name="Others">
/// The person's other profile photos that wait or are approved, to compare the face with. None for a cover.
/// </param>
public sealed record PhotoCheck(ReviewedPerson Person, StoredPhoto Photo, Guid? Replaces, DateTimeOffset UploadedAt,
    PhotoPurpose Purpose, CoveredItem? Cover, IReadOnlyList<StoredPhoto> Others)
{
    /// <summary>The stable code of the purpose.</summary>
    public string PurposeCode => PhotoRules.Code(Purpose);
}

/// <summary>The event or community that a cover belongs to.</summary>
/// <param name="Id">The event or community.</param>
/// <param name="Title">Its title or name.</param>
public sealed record CoveredItem(Guid Id, string Title);
