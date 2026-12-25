using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Connections;

/// <summary>The optional words sent with a connection request. At most 200 characters.</summary>
public sealed class Introduction
{
    /// <summary>The longest introduction.</summary>
    public const int MaxLength = 200;

    private Introduction(string value) => Value = value;

    /// <summary>The cleaned text.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text breaks the rules of <see cref="PlainText"/>.</summary>
    public static Introduction? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text ? new Introduction(text) : null;
}
