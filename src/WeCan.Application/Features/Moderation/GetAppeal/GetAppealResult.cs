using WeCan.Application.Features.Moderation.Appeals;

namespace WeCan.Application.Features.Moderation.GetAppeal;

/// <summary>The outcome of opening an appeal. Contains no HTTP types.</summary>
public abstract record GetAppealResult
{
    private GetAppealResult() { }

    /// <summary>It waits, and the caller may read it.</summary>
    public sealed record Found(Appeal Appeal) : GetAppealResult;

    /// <summary>Nothing waits under this identifier, or somebody else on the team has to look at it.</summary>
    public sealed record NotFound : GetAppealResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetAppealResult;
}
