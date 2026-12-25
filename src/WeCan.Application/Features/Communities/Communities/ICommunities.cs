using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>Communities, as their owners keep them and as others find them.</summary>
/// <remarks>
/// A viewer who may not see a community gets <see cref="Refusal.NotFound"/>, whatever the reason. One who sees it and
/// lacks the role gets <see cref="Refusal.RoleRequired"/>. Every change locks the community, so changes take turns.
/// </remarks>
public interface ICommunities
{
    /// <summary>Saves a draft that only its owner sees.</summary>
    Task<Outcome<Guid>> CreateAsync(Guid userId, CommunityPlan plan, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces what a draft or an active community says about itself. For an active one, the texts and a visibility for
    /// more people wait for staff (decision C47) and replace a change that waited.
    /// </summary>
    Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid communityId, CommunityPlan plan,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Sends a draft to staff, who open it (decision C18). Repeating it changes nothing.</summary>
    Task<Refusal?> SubmitAsync(Guid userId, Guid communityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Closes a community for good. Repeating it changes nothing.</summary>
    Task<Refusal?> CloseAsync(Guid userId, Guid communityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One community that the viewer may see.</summary>
    Task<Outcome<CommunityDetails>> GetAsync(Guid userId, Guid communityId, CancellationToken cancellationToken);

    /// <summary>Active communities that are listed, the newest first.</summary>
    Task<Outcome<Page<CommunityCard>>> BrowseAsync(Guid userId, CommunityFilter filter, PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>Those of the given communities that the viewer may see. The others are left out.</summary>
    Task<IReadOnlyList<CommunityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> communityIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Closes communities that had no owner for too long, and removes closed drafts and what is left of people who went
    /// some time ago. Returns their number.
    /// </summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
