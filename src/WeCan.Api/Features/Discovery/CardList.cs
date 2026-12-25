namespace WeCan.Api.Features.Discovery;

/// <summary>Maps a list of cards to the contract, where the list of a feature that is switched off stays null.</summary>
internal static class CardList
{
    /// <summary>Maps every card.</summary>
    internal static IReadOnlyList<TResponse>? From<TCard, TResponse>(IReadOnlyList<TCard>? cards,
        Func<TCard, TResponse> map) => cards is null ? null : [.. cards.Select(map)];
}
