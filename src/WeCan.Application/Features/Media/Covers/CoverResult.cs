using WeCan.Application.Features.Media.Uploads;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Media.Covers;

/// <summary>The outcome of adding a cover. Contains no HTTP types.</summary>
public abstract record CoverResult
{
    private CoverResult() { }

    /// <summary>It waits for its check.</summary>
    public sealed record Added : CoverResult;

    /// <summary>The caller may not change the cover, or it cannot change now.</summary>
    public sealed record Refused(Refusal Reason) : CoverResult;

    /// <summary>The file could not be used or stored.</summary>
    /// <param name="Reason">Any outcome of an upload but a stored picture.</param>
    public sealed record NotStored(PhotoUploadResult Reason) : CoverResult;
}
