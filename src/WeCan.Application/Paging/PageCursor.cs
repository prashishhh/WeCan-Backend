using System.Buffers.Binary;
using System.Buffers.Text;

namespace WeCan.Application.Paging;

/// <summary>
/// The place after which the next page of a list starts: the time and identifier of the last item shown. The app
/// receives it as opaque text and sends it back unchanged.
/// </summary>
/// <remarks>
/// It holds nothing the page did not already contain. A made-up cursor only starts the caller's own list elsewhere,
/// because each query still applies every access rule.
/// </remarks>
/// <param name="At">The time of the last item, in whole microseconds as PostgreSQL stores it.</param>
/// <param name="Id">The identifier of the last item, which separates items with the same time.</param>
public sealed record PageCursor(DateTimeOffset At, Guid Id)
{
    private const int Size = sizeof(long) + 16;

    /// <summary>The opaque text of the cursor.</summary>
    public string Encode()
    {
        Span<byte> bytes = stackalloc byte[Size];
        BinaryPrimitives.WriteInt64BigEndian(bytes, At.UtcTicks);
        Id.TryWriteBytes(bytes[sizeof(long)..], bigEndian: true, out _);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>Reads a cursor, or returns null for any text <see cref="Encode"/> does not produce.</summary>
    public static PageCursor? TryParse(string? text)
    {
        Span<byte> bytes = stackalloc byte[Size];
        if (text is null || text.Length != Base64Url.GetEncodedLength(Size) || !Base64Url.IsValid(text)
            || !Base64Url.TryDecodeFromChars(text, bytes, out var written) || written != Size)
        {
            return null;
        }

        var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes);
        return ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks
            ? new PageCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new Guid(bytes[sizeof(long)..], bigEndian: true))
            : null;
    }
}
