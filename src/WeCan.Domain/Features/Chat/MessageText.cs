using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Chat;

/// <summary>The text of a chat message. At most 2,000 characters (decision C33).</summary>
/// <remarks>The banned-word filter does not run on it, because chats are never scanned (decision C23).</remarks>
public sealed class MessageText
{
    /// <summary>The longest message.</summary>
    public const int MaxLength = 2000;

    private MessageText(string value) => Value = value;

    /// <summary>The cleaned text.</summary>
    public string Value { get; }

    /// <summary>Returns null when the text breaks the rules of <see cref="PlainText"/>.</summary>
    public static MessageText? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text ? new MessageText(text) : null;
}
