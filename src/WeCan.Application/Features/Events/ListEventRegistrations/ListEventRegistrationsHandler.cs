using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Events.ListEventRegistrations;

/// <summary>Lists who registered, for the organizer.</summary>
public sealed class ListEventRegistrationsHandler(FeatureGate gate, IEventRegistrations registrations)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="cursor">The cursor of the page before.</param>
    /// <param name="limit">The wanted page size.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Page<EventRegistration>>> HandleAsync(Guid eventId, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<EventRegistration>>.Refused(refusal);
        }

        if (PageRequest.TryCreate(cursor, limit) is not { } page)
        {
            return new Outcome<Page<EventRegistration>>.Refused(new Refusal.Invalid());
        }

        return await registrations.ListAsync(entry.UserId, eventId, page, cancellationToken);
    }
}
