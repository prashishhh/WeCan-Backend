namespace WeCan.Application.Paging;

/// <summary>One part of a list.</summary>
/// <param name="Items">The items, in the order of the list.</param>
/// <param name="Next">The place after which the next page starts, or null when nothing follows.</param>
public sealed record Page<T>(IReadOnlyList<T> Items, PageCursor? Next);
