using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Updates;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Events.SendEventUpdate;

/// <summary>Tells everyone registered something about an event.</summary>
public sealed class SendEventUpdateHandler(FeatureGate gate, PublicTextCheck texts, IEventUpdates updates,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="clientId">Given by the app, the same for every attempt to send it.</param>
    /// <param name="input">What the organizer wrote. It may hold a link, because only registered people read it.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(Guid eventId, Guid clientId, string? input,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        if (clientId == Guid.Empty)
        {
            return new Outcome<Guid>.Refused(new Refusal.Invalid("clientUpdateId"));
        }

        if (PlainText.TryClean(input, EventRules.UpdateMaxLength) is not { } text)
        {
            return new Outcome<Guid>.Refused(new Refusal.Invalid("text"));
        }

        return await texts.FindBannedWordAsync("text", text, cancellationToken) is { } banned
            ? new Outcome<Guid>.Refused(banned)
            : await updates.SendAsync(entry.UserId, eventId, clientId, text, clock.GetUtcNow(), cancellationToken);
    }
}
