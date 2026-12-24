using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Api.Features.Profiles;

/// <summary>A complete list of values to choose from.</summary>
/// <param name="Items">The values on offer, by English name.</param>
public sealed record ChoiceListResponse(IReadOnlyList<ChoiceResponse> Items)
{
    /// <summary>Maps the application's list to the contract.</summary>
    internal static ChoiceListResponse From(IReadOnlyList<Choice> items) =>
        new([.. items.Select(item => new ChoiceResponse(item.Code, item.Name, item.NameNe))]);
}
