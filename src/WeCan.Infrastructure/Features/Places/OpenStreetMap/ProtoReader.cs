using System.Buffers.Binary;
using System.Text;

namespace WeCan.Infrastructure.Features.Places.OpenStreetMap;

/// <summary>Reads the fields of one Protocol Buffers message, which is what an OpenStreetMap extract consists of.</summary>
/// <remarks>
/// It covers the few kinds of fields the format uses. Every length is checked against what is left, so a broken file ends in
/// an <see cref="InvalidDataException"/> and never in a read beyond its data.
/// </remarks>
internal ref struct ProtoReader(ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> rest = data;
    private int wireType;

    /// <summary>The number of the field that <see cref="Next"/> found.</summary>
    public int Field { get; private set; }

    /// <summary>Whether nothing is left.</summary>
    public readonly bool IsAtEnd => rest.IsEmpty;

    /// <summary>Goes to the next field. Returns false at the end of the message.</summary>
    public bool Next()
    {
        if (rest.IsEmpty)
        {
            return false;
        }

        var tag = Unsigned();
        wireType = (int)(tag & 7);
        Field = tag >> 3 <= int.MaxValue
            ? (int)(tag >> 3) : throw new InvalidDataException("The extract holds a field with a wrong number.");
        return true;
    }

    /// <summary>Passes over the value of the current field.</summary>
    public void Skip()
    {
        switch (wireType)
        {
            case 0:
                Unsigned();
                break;
            case 1:
                Take(8);
                break;
            case 2:
                Bytes();
                break;
            case 5:
                Take(4);
                break;
            default:
                throw new InvalidDataException("The extract holds a field of an unknown kind.");
        }
    }

    /// <summary>A number without a sign, one byte for each seven bits.</summary>
    public ulong Unsigned()
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            var part = Take(1)[0];
            value |= (ulong)(part & 0x7F) << shift;
            if (part < 0x80)
            {
                return value;
            }
        }

        throw new InvalidDataException("The extract holds a number that is too long.");
    }

    /// <summary>A number that says how much or which one, so it is never negative or very large.</summary>
    public int Count()
    {
        var value = Unsigned();
        return value <= int.MaxValue
            ? (int)value : throw new InvalidDataException("The extract holds a number that is too large.");
    }

    /// <summary>A number with a sign, stored as it is.</summary>
    public long Signed() => unchecked((long)Unsigned());

    /// <summary>A number with a sign, stored so that small ones stay short.</summary>
    public long ZigZag()
    {
        var value = Unsigned();
        return unchecked((long)(value >> 1) ^ -(long)(value & 1));
    }

    /// <summary>A part with its length in front: a message, a text or a packed list.</summary>
    public ReadOnlySpan<byte> Bytes()
    {
        var length = Unsigned();
        return length <= (ulong)rest.Length
            ? Take((int)length) : throw new InvalidDataException("The extract ends in the middle of a field.");
    }

    /// <summary>A text.</summary>
    public string Text() => Encoding.UTF8.GetString(Bytes());

    /// <summary>The length in front of each block of the file, which is not part of any message.</summary>
    public static int BlockLength(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32BigEndian(bytes);

    private ReadOnlySpan<byte> Take(int length)
    {
        if (length > rest.Length)
        {
            throw new InvalidDataException("The extract ends in the middle of a field.");
        }

        var taken = rest[..length];
        rest = rest[length..];
        return taken;
    }
}
