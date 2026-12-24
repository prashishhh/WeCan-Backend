namespace WeCan.Infrastructure.Features.Users.AppleNotifications;

/// <summary>
/// The identifiers Apple may address server-to-server notifications to. Registered only when Apple sign-in is
/// configured.
/// </summary>
/// <param name="Values">The services identifier, and the app's bundle identifier when configured.</param>
internal sealed record AppleNotificationAudiences(IReadOnlyList<string> Values);
