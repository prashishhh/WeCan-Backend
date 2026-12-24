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
    MessageReceived = 3,

    /// <summary>Staff finished the review of the recipient's report. The subject is the report.</summary>
    ReportReviewed = 4,

    /// <summary>Staff warned the recipient. The subject is the account notice.</summary>
    WarningReceived = 5,

    /// <summary>Staff removed something of the recipient. The subject is the account notice.</summary>
    ContentRemoved = 6,

    /// <summary>Staff approved a photo of the recipient. The subject is the photo.</summary>
    PhotoApproved = 7,

    /// <summary>Staff refused a photo of the recipient. The subject is the photo, which holds why.</summary>
    PhotoRefused = 8,

    /// <summary>Someone wants to join the recipient's WE CAN NOW session. The subject is the invitation.</summary>
    NowInvitationReceived = 9,

    /// <summary>Someone accepted the recipient's WE CAN NOW invitation. The subject is the invitation.</summary>
    NowInvitationAccepted = 10,

    /// <summary>The recipient's own WE CAN NOW session is about to end. The subject is the session.</summary>
    NowEnding = 11
}
