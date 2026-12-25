using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Staff;

/// <summary>Why a member of the team did something. Every decision about a person needs one.</summary>
public sealed class ActionReason
{
    /// <summary>The longest reason.</summary>
    public const int MaxLength = 500;

    private ActionReason(string value) => Value = value;

    /// <summary>The trimmed text in Unicode normalization form C.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text is empty or too long, or holds unusable characters.</summary>
    public static ActionReason? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text ? new ActionReason(text) : null;
}
