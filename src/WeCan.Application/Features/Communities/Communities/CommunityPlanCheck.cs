using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>Checks what a person entered about a community, for a new one and for a change.</summary>
public sealed class CommunityPlanCheck(PublicTextCheck texts)
{
    /// <summary>The checked plan, or the first thing that is wrong with it.</summary>
    /// <param name="command">What the app sent.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Outcome<CommunityPlan>> CheckAsync(CommunityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (PlainText.TryClean(command.Name, CommunityRules.NameMaxLength) is not { } name || name.Contains('\n'))
        {
            return Invalid("name");
        }

        if (PlainText.TryClean(command.Description, CommunityRules.DescriptionMaxLength) is not { } description)
        {
            return Invalid("description");
        }

        if (PlainText.TryClean(command.Rules, CommunityRules.RulesMaxLength) is not { } rules)
        {
            return Invalid("rules");
        }

        if (command.Category is not { } category || !DiscoveryProfileRules.IsChoiceCode(category))
        {
            return Invalid("category");
        }

        if (CommunityCodes.ParseScope(command.Scope) is not { } scope)
        {
            return Invalid("scope");
        }

        if (!AreaFits(scope, command.AreaCode))
        {
            return Invalid("areaCode");
        }

        if (CommunityCodes.ParseVisibility(command.Visibility) is not { } visibility)
        {
            return Invalid("visibility");
        }

        if (CommunityCodes.ParseJoining(command.Joining) is not { } joining)
        {
            return Invalid("joining");
        }

        return await texts.FindAsync([("name", name), ("description", description), ("rules", rules)],
            cancellationToken) is { } refusal
            ? new Outcome<CommunityPlan>.Refused(refusal)
            : new Outcome<CommunityPlan>.Done(new CommunityPlan(name, description, rules, category, scope,
                command.AreaCode, visibility, joining));
    }

    private static bool AreaFits(CommunityScope scope, string? areaCode) => areaCode is null
        ? scope is not CommunityScope.Local
        : scope is not CommunityScope.Global && DiscoveryProfileRules.IsChoiceCode(areaCode);

    private static Outcome<CommunityPlan>.Refused Invalid(string field) => new(new Refusal.Invalid(field));
}
