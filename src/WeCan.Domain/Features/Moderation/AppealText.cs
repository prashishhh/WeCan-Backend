using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Moderation;

/// <summary>What a suspended or banned person writes to the team.</summary>
public sealed class AppealText
{
    /// <summary>The longest text.</summary>
    public const int MaxLength = 1_000;

    private AppealText(string value) => Value = value;

    /// <summary>The trimmed text in Unicode normalization form C.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text is empty or too long, or holds unusable characters.</summary>
    public static AppealText? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text ? new AppealText(text) : null;
}
