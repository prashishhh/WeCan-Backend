using WeCan.Application.Features.Moderation.OwnerlessCommunities;

namespace WeCan.Application.Features.Moderation.GetOwnerlessCommunity;

/// <summary>The outcome of opening a community without an owner. Contains no HTTP types.</summary>
public abstract record GetOwnerlessCommunityResult
{
    private GetOwnerlessCommunityResult() { }

    /// <summary>It waits, and the caller may decide about it.</summary>
    public sealed record Found(OwnerlessCommunity Item) : GetOwnerlessCommunityResult;

    /// <summary>Nothing waits under this identifier, or somebody else on the team has to look at it.</summary>
    public sealed record NotFound : GetOwnerlessCommunityResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetOwnerlessCommunityResult;
}
