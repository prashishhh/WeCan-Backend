namespace WeCan.Domain.Features.Events;

/// <summary>Limits and times of events.</summary>
public static class EventRules
{
    /// <summary>The longest title.</summary>
    public const int TitleMaxLength = 80;

    /// <summary>The longest description.</summary>
    public const int DescriptionMaxLength = 2000;

    /// <summary>The longest name of a venue.</summary>
    public const int VenueMaxLength = 200;

    /// <summary>The longest text of an update.</summary>
    public const int UpdateMaxLength = 1000;

    /// <summary>The most people who register.</summary>
    public const int CapacityMax = 1000;

    /// <summary>The most events one person creates within <see cref="Window"/> (decision C33).</summary>
    public const int CreatedPerWindow = 3;

    /// <summary>The most updates about one event within <see cref="Window"/>.</summary>
    public const int UpdatesPerWindow = 5;

    /// <summary>The time a new event or update counts towards its limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>How far ahead an event may start (decision C39).</summary>
    public static readonly TimeSpan FarthestStart = TimeSpan.FromDays(180);

    /// <summary>The longest time between start and end.</summary>
    public static readonly TimeSpan LongestDuration = TimeSpan.FromDays(14);

    /// <summary>How long after its end or cancellation an organizer can still write an update.</summary>
    public static readonly TimeSpan UpdatesStayOpen = TimeSpan.FromDays(7);

    /// <summary>How long a cancelled draft stays, and a registration that was given back after the end.</summary>
    public static readonly TimeSpan LeftoversKeptFor = TimeSpan.FromDays(30);
}
