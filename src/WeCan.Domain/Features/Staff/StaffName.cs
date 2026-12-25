using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Staff;

/// <summary>The name of a member of the team, shown to the rest of the team only.</summary>
public sealed class StaffName
{
    /// <summary>The longest name.</summary>
    public const int MaxLength = 80;

    private StaffName(string value) => Value = value;

    /// <summary>The trimmed name on one line, in Unicode normalization form C.</summary>
    public string Value { get; }

    /// <summary>Returns null when the name is empty, too long, on several lines or holds unusable characters.</summary>
    public static StaffName? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text && !text.Contains('\n', StringComparison.Ordinal)
            ? new StaffName(text) : null;
}
