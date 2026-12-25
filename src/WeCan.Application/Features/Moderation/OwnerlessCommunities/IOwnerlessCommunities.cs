using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Communities;

namespace WeCan.Application.Features.Moderation.OwnerlessCommunities;

/// <summary>Communities whose owner is gone and that no admin could take over (decision C26).</summary>
public interface IOwnerlessCommunities
{
    /// <summary>A read-only community with those who could own it, or null when it is none.</summary>
    Task<OwnerlessCommunity?> FindAsync(Guid staffId, Guid communityId, CancellationToken cancellationToken);

    /// <summary>Makes a member the owner, which opens the community again, and tells them.</summary>
    Task<DecisionOutcome> NameOwnerAsync(Guid communityId, Guid userId, StaffDecision decision,
        CancellationToken cancellationToken);
}

/// <summary>A community that needs an owner.</summary>
/// <param name="Id">The community.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is about.</param>
/// <param name="Rules">How its members treat each other.</param>
/// <param name="FormerOwner">Who owned it.</param>
/// <param name="ReadOnlySince">Since when it has no owner.</param>
/// <param name="Members">How many members it has.</param>
/// <param name="Candidates">Members with an active account: the higher role first, then the longest-serving.</param>
public sealed record OwnerlessCommunity(Guid Id, string Name, string Description, string Rules,
    ReviewedPerson FormerOwner, DateTimeOffset ReadOnlySince, int Members, IReadOnlyList<OwnerCandidate> Candidates)
{
    /// <summary>When it closes unless somebody is named.</summary>
    public DateTimeOffset ClosesAt => ReadOnlySince + CommunityRules.ReadOnlyFor;
}

/// <summary>A member who could own the community.</summary>
/// <param name="Person">Who it is.</param>
/// <param name="Role">Their role.</param>
/// <param name="JoinedAt">Since when they are a member.</param>
public sealed record OwnerCandidate(ReviewedPerson Person, CommunityRole Role, DateTimeOffset JoinedAt)
{
    /// <summary>The stable code of the role.</summary>
    public string RoleCode => CommunityCodes.Code(Role);
}
