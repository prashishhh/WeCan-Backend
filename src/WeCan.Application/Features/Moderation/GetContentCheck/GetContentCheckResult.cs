using WeCan.Application.Features.Moderation.ContentChecks;

namespace WeCan.Application.Features.Moderation.GetContentCheck;

/// <summary>The outcome of opening content to check. Contains no HTTP types.</summary>
public abstract record GetContentCheckResult
{
    private GetContentCheckResult() { }

    /// <summary>It waits, and the caller may decide about it.</summary>
    public sealed record Found(ContentCheck Item) : GetContentCheckResult;

    /// <summary>Nothing waits under this identifier, or somebody else on the team has to look at it.</summary>
    public sealed record NotFound : GetContentCheckResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetContentCheckResult;
}
