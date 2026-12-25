namespace WeCan.Infrastructure.Features.Places.OpenStreetMap;

/// <summary>The tags of one entry: what it is and what mappers wrote about it.</summary>
/// <remarks>
/// It reads from the texts of its block and is only good while that entry is looked at. The names of the mappers are never
/// read.
/// </remarks>
internal readonly struct OsmTags(IReadOnlyList<string> texts, IReadOnlyList<(int Key, int Value)> pairs)
{
    /// <summary>The value of a key, or null.</summary>
    public string? this[string key]
    {
        get
        {
            foreach (var pair in pairs)
            {
                if (texts[pair.Key] == key)
                {
                    return texts[pair.Value];
                }
            }

            return null;
        }
    }
}
