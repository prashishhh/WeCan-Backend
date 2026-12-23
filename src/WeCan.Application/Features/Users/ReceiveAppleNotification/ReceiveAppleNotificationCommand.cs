namespace WeCan.Application.Features.Users.ReceiveAppleNotification;

/// <summary>A server-to-server notification as Apple posted it.</summary>
/// <param name="Payload">The signed token in the body's <c>payload</c> field, or null when it was missing.</param>
public sealed record ReceiveAppleNotificationCommand(string? Payload)
{
    /// <summary>Keeps the token out of any log line that formats the command.</summary>
    public override string ToString() => nameof(ReceiveAppleNotificationCommand);
}
