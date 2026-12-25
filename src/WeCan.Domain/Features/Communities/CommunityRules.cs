namespace WeCan.Domain.Features.Communities;

/// <summary>Limits, times and permissions of communities.</summary>
public static class CommunityRules
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 80;

    /// <summary>The longest description.</summary>
    public const int DescriptionMaxLength = 1000;

    /// <summary>The longest rules.</summary>
    public const int RulesMaxLength = 2000;

    /// <summary>The most communities one person creates within <see cref="Window"/> (decision C33).</summary>
    public const int CreatedPerWindow = 1;

    /// <summary>The time a new community counts towards the limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>How long a refusal stands, of a request by an admin or of an invitation by the invited person.</summary>
    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromDays(30);

    /// <summary>How long staff have to name an owner before a read-only community closes (decision C26).</summary>
    public static readonly TimeSpan ReadOnlyFor = TimeSpan.FromDays(30);

    /// <summary>How long drafts stay after they were closed, and the rows of people who left or were declined.</summary>
    public static readonly TimeSpan LeftoversKeptFor = TimeSpan.FromDays(30);

    /// <summary>The longest post.</summary>
    public const int PostMaxLength = 2000;

    /// <summary>The longest reply.</summary>
    public const int ReplyMaxLength = 1000;

    /// <summary>The most posts one person writes within <see cref="Window"/>, in all communities together.</summary>
    public const int PostsPerWindow = 20;

    /// <summary>The most replies one person writes within <see cref="Window"/>, in all communities together.</summary>
    public const int RepliesPerWindow = 100;

    /// <summary>Where the count of new posts stops.</summary>
    public const int NewPostsCounted = 100;

    /// <summary>Whether a role answers requests, invites, removes people and edits the details.</summary>
    public static bool Manages(CommunityRole role) => role >= CommunityRole.Admin;

    /// <summary>Whether a role deletes what others wrote.</summary>
    public static bool Moderates(CommunityRole role) => role >= CommunityRole.Moderator;

    /// <summary>Whether one member may take another out: the owner anyone, an admin those below them.</summary>
    public static bool MayRemove(CommunityRole by, CommunityRole other) => Manages(by) && by > other;
}
