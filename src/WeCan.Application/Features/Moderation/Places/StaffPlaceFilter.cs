using WeCan.Domain.Features.Places;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Moderation.Places;

/// <summary>What the team narrows its list of places to. An empty part does not narrow it.</summary>
public sealed record StaffPlaceFilter
{
    private StaffPlaceFilter() { }

    /// <summary>A part of the name.</summary>
    public string? Name { get; private init; }

    /// <summary>Only places in this state.</summary>
    public PlaceState? State { get; private init; }

    /// <summary>Only places in this city or municipality.</summary>
    public string? AreaCode { get; private init; }

    /// <summary>Checks what the dashboard sent. Returns null for a wrong value.</summary>
    public static StaffPlaceFilter? TryCreate(string? name, string? state, string? areaCode)
    {
        var known = PlaceRules.State(state);
        return PlainText.TryCleanOptional(name, PlaceRules.NameMaxLength, out var part)
            && (state is null || known is not null)
            && (areaCode is null || DiscoveryProfileRules.IsChoiceCode(areaCode))
                ? new StaffPlaceFilter { Name = part, State = known, AreaCode = areaCode }
                : null;
    }
}
