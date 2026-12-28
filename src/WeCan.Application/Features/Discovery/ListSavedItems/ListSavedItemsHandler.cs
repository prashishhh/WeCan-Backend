using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.ListSavedItems;

/// <summary>Lists what the caller saved. Each item is checked again by the feature that owns it.</summary>
/// <remarks>
/// An item the caller can no longer see stays on the list without its content, so the person can remove it. Items of a
/// feature that is switched off are left out until it is on again.
/// </remarks>
public sealed class ListSavedItemsHandler(ICurrentCaller caller, IFeatureSwitches switches,
    IEnumerable<ISavableItems> sources, ISavedItems saved)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="type">The code of the only type to list, or null for all of them.</param>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListSavedItemsResult> HandleAsync(string? type, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListSavedItemsResult.Forbidden();
        }

        var only = SavedItemRules.Parse(type);
        if ((type is not null && only is null) || PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListSavedItemsResult.Invalid();
        }

        var on = await switches.OnAsync(cancellationToken);
        var open = sources
            .Where(source => (only is null || source.Type == only) && on.Contains(SavedItemRules.Feature(source.Type)))
            .ToDictionary(source => source.Type);
        if (await saved.ListAsync(account.UserId, open.Keys, request, cancellationToken) is not { } page)
        {
            return new ListSavedItemsResult.NotEligible();
        }

        var cards = new Dictionary<(SavedItemType, Guid), ItemCard>();
        foreach (var group in page.Items.GroupBy(item => item.Type))
        {
            var found = await open[group.Key].FindAsync(account.UserId, [.. group.Select(item => item.ItemId)],
                cancellationToken);
            foreach (var (id, card) in found)
            {
                cards[(group.Key, id)] = card;
            }
        }

        return new ListSavedItemsResult.Found(new Page<SavedItemView>(
            [.. page.Items.Select(item => new SavedItemView(SavedItemRules.Code(item.Type), item.ItemId, item.SavedAt,
                cards.GetValueOrDefault((item.Type, item.ItemId))))],
            page.Next));
    }
}
