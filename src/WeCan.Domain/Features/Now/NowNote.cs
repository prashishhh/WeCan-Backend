using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Now;

/// <summary>The short words of a session or an invitation. At most 140 characters.</summary>
public sealed class NowNote
{
    /// <summary>The longest note.</summary>
    public const int MaxLength = 140;

    private NowNote(string value) => Value = value;

    /// <summary>The cleaned text.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text breaks the rules of <see cref="PlainText"/>.</summary>
    public static NowNote? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text ? new NowNote(text) : null;

    /// <summary>
    /// Whether the text holds a phone number, an email address or a link. Strangers read the note of a session, so it
    /// follows the rule of a bio.
    /// </summary>
    public bool HasContactDetails() => ContactDetails.AreIn(Value);
}
