using System.IO.Compression;

namespace WeCan.Infrastructure.Features.Places.OpenStreetMap;

/// <summary>Reads an extract of OpenStreetMap in its PBF format, one block after another.</summary>
/// <remarks>
/// The format is described at https://wiki.openstreetmap.org/wiki/PBF_Format. A file is a row of compressed blocks, each
/// with its own table of texts. Only one block is held in memory. The limits on the size of a block are those of the
/// format, so a harmful file cannot ask for more memory. A file with a feature this reader does not know is refused
/// instead of being read wrongly.
/// </remarks>
internal static class OsmExtract
{
    private const int LongestHeader = 64 * 1024;
    private const int LongestBlock = 32 * 1024 * 1024;

    /// <summary>What to do with the entries. A part that is null is passed over quickly.</summary>
    internal sealed record Visitor
    {
        /// <summary>Called for each point with its position.</summary>
        public Action<long, double, double, OsmTags>? Node { get; init; }

        /// <summary>Called for each line or outline with the points it goes through.</summary>
        public Action<long, IReadOnlyList<long>, OsmTags>? Way { get; init; }

        /// <summary>Called for each group with the ways in it.</summary>
        public Action<long, IReadOnlyList<long>, OsmTags>? Relation { get; init; }
    }

    /// <summary>Reads the whole extract. Throws <see cref="InvalidDataException"/> when it is broken or cut off.</summary>
    public static async Task ReadAsync(Stream extract, Visitor visitor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(extract);
        ArgumentNullException.ThrowIfNull(visitor);
        var length = new byte[sizeof(int)];
        var isStarted = false;
        while (true)
        {
            var read = await extract.ReadAtLeastAsync(length, length.Length, throwOnEndOfStream: false,
                cancellationToken);
            if (read == 0 && isStarted)
            {
                return;
            }

            if (read < length.Length)
            {
                throw new InvalidDataException("The extract is empty or cut off.");
            }

            var (type, size) = ReadHeader(await ReadPartAsync(extract, ProtoReader.BlockLength(length), LongestHeader,
                cancellationToken));
            var block = Unpack(await ReadPartAsync(extract, size, LongestBlock, cancellationToken));
            if (type == "OSMHeader")
            {
                CheckFeatures(block);
                isStarted = true;
            }
            else if (type == "OSMData" && isStarted)
            {
                ReadBlock(block, visitor);
            }
            else if (!isStarted)
            {
                throw new InvalidDataException("The file is no OpenStreetMap extract.");
            }
        }
    }

    private static async Task<byte[]> ReadPartAsync(Stream extract, int size, int longest,
        CancellationToken cancellationToken)
    {
        if (size < 0 || size > longest)
        {
            throw new InvalidDataException("The extract holds a block that is too large.");
        }

        var part = new byte[size];
        try
        {
            await extract.ReadExactlyAsync(part, cancellationToken);
        }
        catch (EndOfStreamException cut)
        {
            throw new InvalidDataException("The extract is cut off.", cut);
        }

        return part;
    }

    private static (string Type, int Size) ReadHeader(byte[] header)
    {
        var (type, size) = ("", -1);
        var reader = new ProtoReader(header);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1:
                    type = reader.Text();
                    break;
                case 3:
                    size = reader.Count();
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        return (type, size);
    }

    private static byte[] Unpack(byte[] blob)
    {
        var size = 0;
        var reader = new ProtoReader(blob);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1:
                    return reader.Bytes().ToArray();
                case 2:
                    size = reader.Count();
                    break;
                case 3 when size is > 0 and <= LongestBlock:
                    var unpacked = new byte[size];
                    using (var packed = new MemoryStream(reader.Bytes().ToArray()))
                    using (var zlib = new ZLibStream(packed, CompressionMode.Decompress))
                    {
                        return zlib.ReadAtLeast(unpacked, size, throwOnEndOfStream: false) == size
                            ? unpacked : throw new InvalidDataException("The extract holds a block that is cut off.");
                    }

                default:
                    throw new InvalidDataException("The extract is packed in a way that is not supported.");
            }
        }

        throw new InvalidDataException("The extract holds an empty block.");
    }

    private static void CheckFeatures(byte[] block)
    {
        var reader = new ProtoReader(block);
        while (reader.Next())
        {
            if (reader.Field != 4)
            {
                reader.Skip();
            }
            else if (reader.Text() is not ("OsmSchema-V0.6" or "DenseNodes"))
            {
                throw new InvalidDataException("The extract needs a feature that is not supported.");
            }
        }
    }

    private static void ReadBlock(byte[] data, Visitor visitor)
    {
        // The tables stand after the entries in some files, so they are read first.
        var block = new Block([], 100, 0, 0);
        var reader = new ProtoReader(data);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1:
                    block = block with { Texts = ReadTexts(reader.Bytes()) };
                    break;
                case 17:
                    block = block with { Granularity = reader.Signed() };
                    break;
                case 19:
                    block = block with { LatitudeOffset = reader.Signed() };
                    break;
                case 20:
                    block = block with { LongitudeOffset = reader.Signed() };
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        reader = new ProtoReader(data);
        while (reader.Next())
        {
            if (reader.Field == 2)
            {
                ReadGroup(reader.Bytes(), block, visitor);
            }
            else
            {
                reader.Skip();
            }
        }
    }

    private static List<string> ReadTexts(ReadOnlySpan<byte> table)
    {
        var texts = new List<string>();
        var reader = new ProtoReader(table);
        while (reader.Next())
        {
            if (reader.Field == 1)
            {
                texts.Add(reader.Text());
            }
            else
            {
                reader.Skip();
            }
        }

        return texts;
    }

    private static void ReadGroup(ReadOnlySpan<byte> group, Block block, Visitor visitor)
    {
        var reader = new ProtoReader(group);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1 when visitor.Node is { } node:
                    ReadNode(reader.Bytes(), block, node);
                    break;
                case 2 when visitor.Node is { } node:
                    ReadDenseNodes(reader.Bytes(), block, node);
                    break;
                case 3 when visitor.Way is { } way:
                    ReadLinked(reader.Bytes(), block, way, isRelation: false);
                    break;
                case 4 when visitor.Relation is { } relation:
                    ReadLinked(reader.Bytes(), block, relation, isRelation: true);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }
    }

    private static void ReadNode(ReadOnlySpan<byte> data, Block block, Action<long, double, double, OsmTags> node)
    {
        var (id, latitude, longitude) = (0L, 0L, 0L);
        List<int> keys = [], values = [];
        var reader = new ProtoReader(data);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1:
                    id = reader.ZigZag();
                    break;
                case 2:
                    keys = Numbers(reader.Bytes());
                    break;
                case 3:
                    values = Numbers(reader.Bytes());
                    break;
                case 8:
                    latitude = reader.ZigZag();
                    break;
                case 9:
                    longitude = reader.ZigZag();
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        node(id, block.Latitude(latitude), block.Longitude(longitude), block.Tags(keys, values));
    }

    // Nodes are stored as columns, and each value as the difference to the one before. The tags of all nodes follow each
    // other in one list, with a zero after each node.
    private static void ReadDenseNodes(ReadOnlySpan<byte> data, Block block,
        Action<long, double, double, OsmTags> node)
    {
        ReadOnlySpan<byte> idColumn = [], latitudeColumn = [], longitudeColumn = [], tagColumn = [];
        var reader = new ProtoReader(data);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1:
                    idColumn = reader.Bytes();
                    break;
                case 8:
                    latitudeColumn = reader.Bytes();
                    break;
                case 9:
                    longitudeColumn = reader.Bytes();
                    break;
                case 10:
                    tagColumn = reader.Bytes();
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        var ids = new ProtoReader(idColumn);
        var latitudes = new ProtoReader(latitudeColumn);
        var longitudes = new ProtoReader(longitudeColumn);
        var tags = new ProtoReader(tagColumn);
        var (id, latitude, longitude) = (0L, 0L, 0L);
        var pairs = new List<(int, int)>();
        while (!ids.IsAtEnd)
        {
            id += ids.ZigZag();
            latitude += latitudes.ZigZag();
            longitude += longitudes.ZigZag();
            pairs.Clear();
            while (!tags.IsAtEnd && tags.Unsigned() is > 0 and var key)
            {
                pairs.Add((block.Index(key), block.Index(tags.Unsigned())));
            }

            node(id, block.Latitude(latitude), block.Longitude(longitude), new OsmTags(block.Texts, pairs));
        }
    }

    // A way lists points, and a relation lists members of three kinds, of which only the ways matter.
    private static void ReadLinked(ReadOnlySpan<byte> data, Block block,
        Action<long, IReadOnlyList<long>, OsmTags> found, bool isRelation)
    {
        var id = 0L;
        List<int> keys = [], values = [];
        ReadOnlySpan<byte> linkColumn = [], kindColumn = [];
        var reader = new ProtoReader(data);
        while (reader.Next())
        {
            switch (reader.Field)
            {
                case 1:
                    id = reader.Signed();
                    break;
                case 2:
                    keys = Numbers(reader.Bytes());
                    break;
                case 3:
                    values = Numbers(reader.Bytes());
                    break;
                case 8 when !isRelation:
                case 9 when isRelation:
                    linkColumn = reader.Bytes();
                    break;
                case 10 when isRelation:
                    kindColumn = reader.Bytes();
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        const ulong Way = 1;
        var links = new List<long>();
        var list = new ProtoReader(linkColumn);
        var kinds = new ProtoReader(kindColumn);
        var link = 0L;
        while (!list.IsAtEnd)
        {
            link += list.ZigZag();
            if (!isRelation || kinds.Unsigned() == Way)
            {
                links.Add(link);
            }
        }

        found(id, links, block.Tags(keys, values));
    }

    private static List<int> Numbers(ReadOnlySpan<byte> packed)
    {
        var numbers = new List<int>();
        var reader = new ProtoReader(packed);
        while (!reader.IsAtEnd)
        {
            numbers.Add(reader.Count());
        }

        return numbers;
    }

    /// <summary>What the entries of one block share: the texts, and how positions are stored.</summary>
    private sealed record Block(List<string> Texts, long Granularity, long LatitudeOffset,
        long LongitudeOffset)
    {
        private const double Unit = 1e-9;

        public double Latitude(long stored) => Unit * (LatitudeOffset + (Granularity * stored));

        public double Longitude(long stored) => Unit * (LongitudeOffset + (Granularity * stored));

        public int Index(ulong stored) => stored < (ulong)Texts.Count
            ? (int)stored : throw new InvalidDataException("The extract names a text it does not hold.");

        public OsmTags Tags(List<int> keys, List<int> values) => keys.Count == values.Count
            ? new OsmTags(Texts, [.. keys.Zip(values, (key, value) => (Index((ulong)key), Index((ulong)value)))])
            : throw new InvalidDataException("The extract holds a tag without a value.");
    }
}
