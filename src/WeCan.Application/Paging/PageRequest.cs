namespace WeCan.Application.Paging;

/// <summary>Which part of a list is asked for.</summary>
/// <param name="After">The place after which the page starts, or null for the first page.</param>
/// <param name="Limit">The most items to return.</param>
public sealed record PageRequest(PageCursor? After, int Limit)
{
    /// <summary>The page size when the app names none.</summary>
    public const int DefaultLimit = 20;

    /// <summary>The largest page.</summary>
    public const int MaxLimit = 50;

    /// <summary>Checks what the app sent. Returns null for an unknown cursor or a limit outside 1 to 50.</summary>
    public static PageRequest? TryCreate(string? cursor, int? limit)
    {
        var after = cursor is null ? null : PageCursor.TryParse(cursor);
        return (cursor is null || after is not null) && limit is null or (>= 1 and <= MaxLimit)
            ? new PageRequest(after, limit ?? DefaultLimit)
            : null;
    }

    /// <summary>
    /// How many items a query asks for: one more than the limit, which shows whether another page follows without
    /// counting the list.
    /// </summary>
    public int Fetch => Limit + 1;

    /// <summary>Builds the page from the items a query found when it asked for <see cref="Fetch"/>.</summary>
    /// <param name="found">The items, in the order of the list.</param>
    /// <param name="cursor">The place of one item in that order.</param>
    public Page<T> ToPage<T>(IReadOnlyList<T> found, Func<T, PageCursor> cursor)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(cursor);
        return found.Count > Limit
            ? new Page<T>([.. found.Take(Limit)], cursor(found[Limit - 1]))
            : new Page<T>(found, null);
    }
}
