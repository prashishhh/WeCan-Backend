using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.ListOpportunityCategories;

/// <summary>Lists the kinds of listings, for the form and the filter of the app.</summary>
public sealed class ListOpportunityCategoriesHandler(FeatureGate gate, IOpportunities opportunities)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<IReadOnlyList<Choice>>> HandleAsync(CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<IReadOnlyList<Choice>>.Refused(refusal)
            : await opportunities.CategoriesAsync(entry.UserId, cancellationToken);
    }
}
