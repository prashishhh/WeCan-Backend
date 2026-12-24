namespace WeCan.Application.Features.Users.ReceiveAppleNotification;

/// <summary>The answer to Apple.</summary>
public enum ReceiveAppleNotificationResult
{
    /// <summary>The notification was Apple's and was applied, or needed nothing.</summary>
    Accepted = 1,

    /// <summary>The body held no token that Apple signed for WeCan. Nothing changed.</summary>
    Rejected = 2
}
