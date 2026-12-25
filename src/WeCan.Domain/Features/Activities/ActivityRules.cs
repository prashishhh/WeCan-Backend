using WeCan.Domain.Features.Plans;

namespace WeCan.Domain.Features.Activities;

/// <summary>Limits and times of activities.</summary>
public static class ActivityRules
{
    /// <summary>The longest title.</summary>
    public const int TitleMaxLength = 80;

    /// <summary>The longest description.</summary>
    public const int DescriptionMaxLength = 1000;

    /// <summary>The longest name of a meeting place.</summary>
    public const int MeetingPlaceMaxLength = 200;

    /// <summary>The longest note about costs.</summary>
    public const int CostNoteMaxLength = 140;

    /// <summary>The smallest group, with the host (decision C33).</summary>
    public const int CapacityMin = 2;

    /// <summary>The largest group, with the host (decision C33).</summary>
    public const int CapacityMax = 50;

    /// <summary>The most activities one person creates within <see cref="Window"/> (decision C33).</summary>
    public const int CreatedPerWindow = 5;

    /// <summary>How often one person asks to join the same activity, so nobody asks and withdraws without end.</summary>
    public const int RequestsPerActivity = 3;

    /// <summary>The time a new activity counts towards the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>How far ahead an activity may start (decision C33).</summary>
    public static readonly TimeSpan FarthestStart = TimeSpan.FromDays(90);

    /// <summary>The longest time between start and end, for a trek of several days (decision C39).</summary>
    public static readonly TimeSpan LongestDuration = TimeSpan.FromDays(7);

    /// <summary>How long the group chat accepts messages after the end (decision C33).</summary>
    public static readonly TimeSpan ChatStaysOpen = TimeSpan.FromDays(7);

    /// <summary>
    /// How long a cancelled draft stays, and the requests and invitations that did not become a seat after the end.
    /// </summary>
    public static readonly TimeSpan LeftoversKeptFor = TimeSpan.FromDays(30);
}
