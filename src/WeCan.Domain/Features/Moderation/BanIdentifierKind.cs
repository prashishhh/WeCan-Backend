namespace WeCan.Domain.Features.Moderation;

/// <summary>
/// The verified contacts that a banned person is recognized by. Values match <c>ban_identifiers.kind</c>. A device, a
/// network address or a name is never one of them.
/// </summary>
public enum BanIdentifierKind : short
{
    /// <summary>The Google account.</summary>
    Google = 1,

    /// <summary>The Apple account.</summary>
    Apple = 2,

    /// <summary>The email address.</summary>
    Email = 3,

    /// <summary>The phone number. Numbers are given to new people, so it never stops anybody by itself.</summary>
    Phone = 4
}
