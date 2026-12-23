namespace WeCan.Application.Features.Users.AppleNotifications;

/// <summary>
/// Reads a server-to-server notification from Apple: a token signed with one of Apple's published keys, issued by
/// Apple for WeCan, that names one Apple ID and what happened to it.
/// </summary>
public interface IAppleNotificationReader
{
    /// <summary>
    /// Returns the notification, or null when the token is not one Apple signed for WeCan, or names no Apple ID.
    /// </summary>
    /// <param name="payload">The signed token from the request body, as Apple sent it.</param>
    /// <param name="cancellationToken">Cancels fetching Apple's keys.</param>
    Task<AppleNotification?> ReadAsync(string payload, CancellationToken cancellationToken);
}

/// <summary>A notification Apple signed: what happened, and to which Apple ID.</summary>
/// <param name="Type">What Apple reports.</param>
/// <param name="Subject">Apple's stable identifier of the Apple ID, as at sign-in.</param>
public sealed record AppleNotification(AppleNotificationType Type, string Subject)
{
    /// <summary>Keeps the Apple identifier out of any log line that formats the notification.</summary>
    public override string ToString() => $"{nameof(AppleNotification)} {{ Type = {Type} }}";
}

/// <summary>The kinds of notification Apple sends.</summary>
public enum AppleNotificationType
{
    /// <summary>A type WeCan does not act on, including any Apple adds later.</summary>
    Other = 0,

    /// <summary>The person turned on forwarding to their private relay address.</summary>
    EmailEnabled = 1,

    /// <summary>The person turned off forwarding to their private relay address.</summary>
    EmailDisabled = 2,

    /// <summary>The person stopped using Sign in with Apple for WeCan.</summary>
    ConsentRevoked = 3,

    /// <summary>The person deleted their Apple ID.</summary>
    AppleIdDeleted = 4
}
