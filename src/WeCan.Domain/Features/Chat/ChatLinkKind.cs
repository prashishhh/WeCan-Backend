namespace WeCan.Domain.Features.Chat;

/// <summary>
/// Why two people may write to each other. Values match <c>conversation_links.kind</c> and are never renumbered.
/// </summary>
public enum ChatLinkKind
{
    /// <summary>An accepted connection request.</summary>
    Connection = 1,

    /// <summary>An accepted WE CAN NOW invitation.</summary>
    NowInvitation = 2,

    /// <summary>An accepted application to an opportunity.</summary>
    Application = 3
}
