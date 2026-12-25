using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Profiles;

/// <summary>A checked search text for areas: 2 to 50 characters in any script, with at least two letters.</summary>
public sealed class AreaQuery
{
    /// <summary>The longest search text.</summary>
    public const int MaxLength = 50;

    /// <summary>The most areas one search returns.</summary>
    public const int ResultLimit = 20;

    private AreaQuery(string value) => Value = value;

    /// <summary>The trimmed text in Unicode normalization form C.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text is too short or too long, or holds control or unpaired characters.</summary>
    public static AreaQuery? TryCreate(string? input) =>
        SearchText.Clean(input, MaxLength) is { } text ? new AreaQuery(text) : null;
}
