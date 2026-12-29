using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>Listings, as their publishers write them and as others find them.</summary>
/// <remarks>
/// A viewer who may not see a listing gets <see cref="Refusal.NotFound"/>, whatever the reason. Every change locks the
/// listing, so changes, the check by staff and closing take turns.
/// </remarks>
public interface IOpportunities
{
    /// <summary>The kinds of listings, by English name.</summary>
    Task<Outcome<IReadOnlyList<Choice>>> CategoriesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The skills that a listing can look for, by English name.</summary>
    Task<Outcome<IReadOnlyList<Choice>>> SkillsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a draft that only its publisher sees. The same <paramref name="clientId"/> of the same person gives the first
    /// one back, so an attempt whose answer got lost can be repeated.
    /// </summary>
    Task<Outcome<Guid>> CreateAsync(Guid userId, Listing listing, Guid? clientId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>How many new listings the person can still make now.</summary>
    Task<Outcome<PlanAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces what a listing says. For a published one, only the deadline and the community apply at once. The rest waits
    /// for staff (decision C47) and replaces a change that waited.
    /// </summary>
    Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid opportunityId, Listing listing, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Sends a draft to staff, who check every listing (decision C20). Answers the state after that. Repeating it changes
    /// nothing.
    /// </summary>
    Task<Outcome<OpportunityState>> PublishAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Closes a listing for good. Repeating it changes nothing.</summary>
    Task<Refusal?> CloseAsync(Guid userId, Guid opportunityId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One listing that the viewer may see.</summary>
    Task<Outcome<OpportunityDetails>> GetAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Open listings, or those of one community, the newest first.</summary>
    Task<Outcome<Page<OpportunityCard>>> BrowseAsync(Guid userId, OpportunityFilter filter, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Those of the given listings that the viewer may see. The others are left out.</summary>
    Task<IReadOnlyList<OpportunityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> opportunityIds,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes closed drafts, and applications that led to nothing, some time after the listing closed. Returns how many.</summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
