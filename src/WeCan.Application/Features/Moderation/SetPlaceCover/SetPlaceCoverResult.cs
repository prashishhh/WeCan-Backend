using WeCan.Application.Features.Media.Uploads;
using WeCan.Application.Features.Moderation.Decisions;

namespace WeCan.Application.Features.Moderation.SetPlaceCover;

/// <summary>The outcome of giving a place a cover. Contains no HTTP types.</summary>
public abstract record SetPlaceCoverResult
{
    private SetPlaceCoverResult() { }

    /// <summary>It is saved, or refused for a reason that every decision of staff shares.</summary>
    public sealed record Answered(DecisionResult Reason) : SetPlaceCoverResult;

    /// <summary>The file could not be used or stored.</summary>
    /// <param name="Reason">Any outcome of an upload but a stored picture.</param>
    public sealed record NotStored(PhotoUploadResult Reason) : SetPlaceCoverResult;
}
