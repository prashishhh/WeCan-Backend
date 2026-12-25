using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>Checks what a publisher entered, for a new listing and for a change.</summary>
public sealed class OpportunityCheck(PublicTextCheck texts, TimeProvider clock)
{
    /// <summary>The checked listing, or the first thing that is wrong with it.</summary>
    /// <param name="command">What the app sent.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Outcome<Listing>> CheckAsync(OpportunityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (PlainText.TryClean(command.Title, OpportunityRules.TitleMaxLength) is not { } title || title.Contains('\n'))
        {
            return Invalid("title");
        }

        if (PlainText.TryClean(command.Description, OpportunityRules.DescriptionMaxLength) is not { } description)
        {
            return Invalid("description");
        }

        if (command.Category is not { } category || !DiscoveryProfileRules.IsChoiceCode(category))
        {
            return Invalid("category");
        }

        string[] skills = [.. (command.Skills ?? []).Distinct(StringComparer.Ordinal)];
        if (skills.Length > OpportunityRules.SkillsMax || !skills.All(DiscoveryProfileRules.IsChoiceCode))
        {
            return Invalid("skills");
        }

        if (OpportunityCodes.ParseArrangement(command.WorkArrangement) is not { } arrangement)
        {
            return Invalid("workArrangement");
        }

        // People who work at one place have to know where that is.
        if (command.AreaCode is { } area
            ? !DiscoveryProfileRules.IsChoiceCode(area)
            : arrangement is not WorkArrangement.Remote)
        {
            return Invalid("areaCode");
        }

        var now = clock.GetUtcNow();
        if (command.Deadline is { } deadline
            && (deadline <= now || deadline - now > OpportunityRules.FarthestDeadline))
        {
            return Invalid("deadline");
        }

        return await texts.FindAsync([("title", title), ("description", description)], cancellationToken) is { } refusal
            ? new Outcome<Listing>.Refused(refusal)
            : new Outcome<Listing>.Done(new Listing(title, description, category, skills, arrangement,
                command.AreaCode, command.Deadline?.ToUniversalTime(), command.CommunityId));
    }

    private static Outcome<Listing>.Refused Invalid(string field) => new(new Refusal.Invalid(field));
}
