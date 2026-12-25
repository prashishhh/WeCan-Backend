namespace WeCan.Domain.Features.Now;

/// <summary>Limits and times of WE CAN NOW.</summary>
public static class NowRules
{
    /// <summary>The most invitations one person sends within <see cref="Window"/> (decision C33).</summary>
    public const int InvitationsPerWindow = 20;

    /// <summary>The time an invitation counts towards the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>How long a chat accepts messages after the end of the session that opened it (decision C11).</summary>
    public static readonly TimeSpan ChatStaysOpen = TimeSpan.FromHours(24);

    /// <summary>How long before the end the publisher is told.</summary>
    public static readonly TimeSpan EndingNotice = TimeSpan.FromMinutes(10);

    /// <summary>How long a closed session and its invitations stay, so that they can still be reported.</summary>
    public static readonly TimeSpan KeptAfterClosing = TimeSpan.FromDays(30);

    /// <summary>The lengths a session can have, in minutes.</summary>
    public static IReadOnlyList<int> Lengths { get; } = [30, 60, 90, 120];
}
