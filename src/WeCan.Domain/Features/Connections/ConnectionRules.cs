namespace WeCan.Domain.Features.Connections;

/// <summary>Limits and times of connection requests.</summary>
public static class ConnectionRules
{
    /// <summary>The most requests one person sends within <see cref="Window"/> (decision C33).</summary>
    public const int PerWindow = 20;

    /// <summary>
    /// The most requests one person sends to the same person within <see cref="Window"/>, so that taking a request back
    /// and sending it again cannot be used to disturb someone (decision C39).
    /// </summary>
    public const int PerPersonAndWindow = 1;

    /// <summary>The declines by one person after which the sender cannot ask them again (decision C12).</summary>
    public const int FinalDeclines = 2;

    /// <summary>The time a request counts towards the limits.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>How long a request waits for an answer.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    /// <summary>How long after a decline the sender may ask once more (decision C12).</summary>
    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromDays(30);

    /// <summary>
    /// How long a closed request stays, so that it can still be reported. Then a declined one loses its introduction,
    /// and any other is removed.
    /// </summary>
    public static readonly TimeSpan KeptAfterClosing = TimeSpan.FromDays(30);
}
