using WeCan.Domain.Text;

namespace WeCan.Domain.Features.Events;

/// <summary>The address where an online event takes place. Only registered people and the organizer read it.</summary>
public sealed record OnlineLink
{
    /// <summary>The longest accepted address.</summary>
    public const int MaxLength = 500;

    private OnlineLink(string value) => Value = value;

    /// <summary>The address.</summary>
    public string Value { get; }

    /// <summary>
    /// Checks what an organizer entered. Returns null for anything but an https address of a named site, and for one that
    /// carries a sign-in or hides its site behind one.
    /// </summary>
    public static OnlineLink? TryCreate(string? input) =>
        PlainText.TryClean(input, MaxLength) is { } text && !text.Any(char.IsWhiteSpace)
            && Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            && address.HostNameType is UriHostNameType.Dns && address.Host.Contains('.') && address.UserInfo.Length == 0
            && address.AbsoluteUri.Length <= MaxLength
                ? new OnlineLink(address.AbsoluteUri)
                : null;
}
