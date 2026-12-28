using WeCan.Application.Paging;

namespace WeCan.Application.Features.Discovery.ListSavedItems;

/// <summary>The outcome of listing the saved items. Contains no HTTP types.</summary>
public abstract record ListSavedItemsResult
{
    private ListSavedItemsResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<SavedItemView> Page) : ListSavedItemsResult;

    /// <summary>The type, the cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListSavedItemsResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListSavedItemsResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListSavedItemsResult;
}
