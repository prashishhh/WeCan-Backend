using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.ListActivityMembers;

/// <summary>Lists who takes part, and for the host also who waits or is invited.</summary>
public sealed class ListActivityMembersHandler(FeatureGate gate, IActivityMembers members)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="status">Which people: accepted, pending or invited.</param>
    /// <param name="cursor">The cursor of the page before.</param>
    /// <param name="limit">The wanted page size.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Page<ActivityMember>>> HandleAsync(Guid activityId, string? status,
        string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<ActivityMember>>.Refused(refusal);
        }

        if (ActivityCodes.ParseListed(status) is not { } state || PageRequest.TryCreate(cursor, limit) is not { } page)
        {
            return new Outcome<Page<ActivityMember>>.Refused(new Refusal.Invalid());
        }

        return await members.ListAsync(entry.UserId, activityId, state, page, cancellationToken);
    }
}
