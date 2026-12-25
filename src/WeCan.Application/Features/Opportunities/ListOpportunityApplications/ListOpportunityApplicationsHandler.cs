using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.ListOpportunityApplications;

/// <summary>Lists who applied to a listing, for its publisher only.</summary>
public sealed class ListOpportunityApplicationsHandler(FeatureGate gate, IOpportunityApplications applications)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="status">Which ones: pending, accepted or declined. Pending when it is left out.</param>
    /// <param name="cursor">The cursor of the page before.</param>
    /// <param name="limit">The wanted page size.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Page<OpportunityApplication>>> HandleAsync(Guid opportunityId, string? status, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<OpportunityApplication>>.Refused(refusal);
        }

        return OpportunityCodes.ParseListed(status) is { } state && PageRequest.TryCreate(cursor, limit) is { } page
            ? await applications.ListAsync(entry.UserId, opportunityId, state, page, cancellationToken)
            : new Outcome<Page<OpportunityApplication>>.Refused(new Refusal.Invalid());
    }
}
