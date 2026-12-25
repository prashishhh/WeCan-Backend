using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Plans;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Events.Events;

/// <summary>Checks what an organizer entered, for a new event and for a change.</summary>
public sealed class EventPlanCheck(PublicTextCheck texts, TimeProvider clock)
{
    /// <summary>The checked plan, or the first thing that is wrong with it.</summary>
    /// <param name="command">What the app sent.</param>
    /// <param name="isNew">
    /// Whether it is a new event, whose registration cannot be over yet. In a change it can: the organizer still corrects
    /// the venue after registration ended.
    /// </param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Outcome<EventPlan>> CheckAsync(EventCommand command, bool isNew,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (PlainText.TryClean(command.Title, EventRules.TitleMaxLength) is not { } title || title.Contains('\n'))
        {
            return Invalid("title");
        }

        if (PlainText.TryClean(command.Description, EventRules.DescriptionMaxLength) is not { } description)
        {
            return Invalid("description");
        }

        if (command.Category is not { } category || !DiscoveryProfileRules.IsChoiceCode(category))
        {
            return Invalid("category");
        }

        if (command.AreaCode is not { } area || !DiscoveryProfileRules.IsChoiceCode(area))
        {
            return Invalid("areaCode");
        }

        var now = clock.GetUtcNow();
        if (PlanTime.TryCreate(command.StartsAt, command.EndsAt, command.TimeZone, EventRules.FarthestStart,
            EventRules.LongestDuration, now) is not { } time)
        {
            return Invalid("time");
        }

        if (!PlainText.TryCleanOptional(command.Venue, EventRules.VenueMaxLength, out var venue))
        {
            return Invalid("venue");
        }

        var link = OnlineLink.TryCreate(command.OnlineLink);
        if (link is null && !string.IsNullOrWhiteSpace(command.OnlineLink))
        {
            return Invalid("onlineLink");
        }

        // People have to know where to go.
        if (venue is null && command.PlaceId is null && link is null)
        {
            return Invalid("venue");
        }

        if (command.Capacity is < 1 or > EventRules.CapacityMax)
        {
            return Invalid("capacity");
        }

        if (command.RegistrationEndsAt is { } ends && ((isNew && ends <= now) || ends > time.StartsAt))
        {
            return Invalid("registrationEndsAt");
        }

        if (EventCodes.ParseVisibility(command.Visibility) is not { } visibility)
        {
            return Invalid("visibility");
        }

        if (visibility is EventVisibility.Community && command.CommunityId is null)
        {
            return Invalid("communityId");
        }

        return await texts.FindAsync([("title", title), ("description", description), ("venue", venue)],
            cancellationToken) is { } refusal
            ? new Outcome<EventPlan>.Refused(refusal)
            : new Outcome<EventPlan>.Done(new EventPlan(title, description, category, area, time, venue,
                command.PlaceId, link,
                command.Capacity, command.RegistrationEndsAt?.ToUniversalTime(), visibility, command.CommunityId));
    }

    private static Outcome<EventPlan>.Refused Invalid(string field) => new(new Refusal.Invalid(field));
}
