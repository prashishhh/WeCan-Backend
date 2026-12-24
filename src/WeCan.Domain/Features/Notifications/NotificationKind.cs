namespace WeCan.Domain.Features.Notifications;

/// <summary>
/// What a notification is about. Values match <c>notifications.kind</c> and are never renumbered. Each feature adds its
/// own.
/// </summary>
public enum NotificationKind
{
    /// <summary>Someone asks to connect. The subject is the request.</summary>
    ConnectionRequested = 1,

    /// <summary>Someone accepted the recipient's request. The subject is the connection.</summary>
    ConnectionAccepted = 2,

    /// <summary>Someone wrote in a chat. The subject is the chat, which has one notification until it is read.</summary>
    MessageReceived = 3
}
