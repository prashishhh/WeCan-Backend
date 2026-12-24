using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Plans;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>Checks what a host entered, for a new activity and for a change.</summary>
public sealed class ActivityPlanCheck(PublicTextCheck texts, TimeProvider clock)
{
    /// <summary>The checked plan, or the first thing that is wrong with it.</summary>
    /// <param name="command">What the app sent.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Outcome<ActivityPlan>> CheckAsync(ActivityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (PlainText.TryClean(command.Title, ActivityRules.TitleMaxLength) is not { } title || title.Contains('\n'))
        {
            return Invalid("title");
        }

        if (PlainText.TryClean(command.Description, ActivityRules.DescriptionMaxLength) is not { } description)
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

        if (PlanTime.TryCreate(command.StartsAt, command.EndsAt, command.TimeZone, ActivityRules.LongestDuration,
            clock.GetUtcNow()) is not { } time)
        {
            return Invalid("time");
        }

        if (!TryOptional(command.MeetingPlace, ActivityRules.MeetingPlaceMaxLength, out var place))
        {
            return Invalid("meetingPlace");
        }

        if (ActivityCodes.ParsePlaceShownTo(command.PlaceShownTo ?? ActivityCodes.PlaceForMembers)
            is not { } placeForEveryone)
        {
            return Invalid("placeShownTo");
        }

        if (command.Capacity is < ActivityRules.CapacityMin or > ActivityRules.CapacityMax)
        {
            return Invalid("capacity");
        }

        if (ActivityCodes.ParseJoining(command.Joining) is not { } joining)
        {
            return Invalid("joining");
        }

        if (ActivityCodes.ParseVisibility(command.Visibility) is not { } visibility)
        {
            return Invalid("visibility");
        }

        if (visibility is ActivityVisibility.Community ? command.CommunityId is null
            : visibility is ActivityVisibility.InviteOnly && command.CommunityId is not null)
        {
            return Invalid("communityId");
        }

        if (!TryOptional(command.CostNote, ActivityRules.CostNoteMaxLength, out var cost))
        {
            return Invalid("costNote");
        }

        return await texts.FindAsync([("title", title), ("description", description), ("meetingPlace", place),
            ("costNote", cost)], cancellationToken) is { } refusal
            ? new Outcome<ActivityPlan>.Refused(refusal)
            : new Outcome<ActivityPlan>.Done(new ActivityPlan(title, description, category, area, time, place,
                placeForEveryone, command.Capacity, joining, visibility, command.CommunityId, cost));
    }

    // An empty text is none, not a wrong one.
    private static bool TryOptional(string? input, int maxLength, out string? text)
    {
        text = PlainText.TryClean(input, maxLength);
        return text is not null || string.IsNullOrWhiteSpace(input);
    }

    private static Outcome<ActivityPlan>.Refused Invalid(string field) => new(new Refusal.Invalid(field));
}
