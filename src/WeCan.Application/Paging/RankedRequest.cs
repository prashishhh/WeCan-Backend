using System.Buffers.Binary;
using System.Buffers.Text;

namespace WeCan.Application.Paging;

/// <summary>One part of a list that is ordered by how well its items fit the caller.</summary>
/// <param name="Items">The items, in the order of the list.</param>
/// <param name="NextCursor">Where the next page starts, or null when nothing follows.</param>
public sealed record RankedPage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Which part of a ranked list is asked for.</summary>
/// <remarks>
/// The cursor holds only how many items came before. The rank itself is never shown, and a cursor that named the last
/// person would tell where somebody stands who has hidden or blocked the caller since. The price is small: an item can
/// repeat or be skipped when the list changes between two pages.
/// </remarks>
/// <param name="Skip">How many items came before.</param>
/// <param name="Limit">The most items to return.</param>
public sealed record RankedRequest(int Skip, int Limit)
{
    /// <summary>Where every ranked list ends. A filter reaches what lies further down.</summary>
    public const int Depth = 1000;

    /// <summary>Checks what the app sent. Returns null for an unknown cursor or a limit outside 1 to 50.</summary>
    public static RankedRequest? TryCreate(string? cursor, int? limit)
    {
        var skip = cursor is null ? 0 : Parse(cursor);
        return skip is { } found && limit is null or (>= 1 and <= PageRequest.MaxLimit)
            ? new RankedRequest(skip!.Value, limit ?? PageRequest.DefaultLimit)
            : null;
    }

    /// <summary>How many items a query asks for: one more than the limit, which shows whether another page follows.</summary>
    public int Fetch => Limit + 1;

    /// <summary>Builds the page from the items a query found when it asked for <see cref="Fetch"/>.</summary>
    public RankedPage<T> ToPage<T>(IReadOnlyList<T> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        return new RankedPage<T>([.. found.Take(Limit)],
            found.Count > Limit && Skip + Limit < Depth ? Encode(Skip + Limit) : null);
    }

    private static string Encode(int skip)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(bytes, skip);
        return Base64Url.EncodeToString(bytes);
    }

    private static int? Parse(string text)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        if (text.Length != Base64Url.GetEncodedLength(sizeof(int)) || !Base64Url.IsValid(text)
            || !Base64Url.TryDecodeFromChars(text, bytes, out var written) || written != sizeof(int))
        {
            return null;
        }

        var skip = BinaryPrimitives.ReadInt32BigEndian(bytes);
        return skip is > 0 and < Depth ? skip : null;
    }
}
