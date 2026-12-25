using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Opportunities.ApplyToOpportunity;

/// <summary>Applies to a listing with a short introduction. No chat opens before the publisher accepts.</summary>
public sealed class ApplyToOpportunityHandler(FeatureGate gate, PublicTextCheck texts,
    IOpportunityApplications applications, TimeProvider clock)
{
    /// <summary>The field, as the contract names it.</summary>
    private const string Field = "introduction";

    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="introduction">What the person writes to the publisher.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<OwnApplication>> HandleAsync(Guid opportunityId, string? introduction, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<OwnApplication>.Refused(refusal);
        }

        if (PlainText.TryClean(introduction, OpportunityRules.IntroductionMaxLength) is not { } words)
        {
            return new Outcome<OwnApplication>.Refused(new Refusal.Invalid(Field));
        }

        // Only the publisher reads it, so contact details are allowed.
        return await texts.FindBannedWordAsync(Field, words, cancellationToken) is { } banned
            ? new Outcome<OwnApplication>.Refused(banned)
            : await applications.ApplyAsync(entry.UserId, opportunityId, words, clock.GetUtcNow(), cancellationToken);
    }
}
