namespace WeCan.Domain.Features.Notifications;

/// <summary>What a person can switch off on their phone (decision C24). Everything else stays in the app.</summary>
public enum AlertGroup
{
    /// <summary>New chat messages.</summary>
    Messages,

    /// <summary>Others who ask to connect, to join or to be accepted.</summary>
    Requests,

    /// <summary>Invitations by others.</summary>
    Invitations,

    /// <summary>The answers to the person's own requests and invitations.</summary>
    Answers,

    /// <summary>Changed and cancelled plans.</summary>
    Changes,

    /// <summary>The one reminder before a plan starts.</summary>
    Reminders
}
