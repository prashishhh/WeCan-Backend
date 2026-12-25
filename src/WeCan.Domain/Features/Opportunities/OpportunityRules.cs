namespace WeCan.Domain.Features.Opportunities;

/// <summary>Limits and times of listings.</summary>
public static class OpportunityRules
{
    /// <summary>The longest title.</summary>
    public const int TitleMaxLength = 80;

    /// <summary>The longest description.</summary>
    public const int DescriptionMaxLength = 2000;

    /// <summary>The most skills a listing names.</summary>
    public const int SkillsMax = 10;

    /// <summary>The most listings one person creates within <see cref="Window"/> (decision C33).</summary>
    public const int CreatedPerWindow = 3;

    /// <summary>The time a new listing counts towards its limit.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>
    /// How long a listing without a deadline is open, from its first publication (decision C33). The column
    /// <c>opportunities.closes_at</c> follows the same rule.
    /// </summary>
    public static readonly TimeSpan OpenFor = TimeSpan.FromDays(60);

    /// <summary>How far ahead a deadline may be.</summary>
    public static readonly TimeSpan FarthestDeadline = TimeSpan.FromDays(180);

    /// <summary>How long a closed draft stays, and an application that led to nothing after its listing closed.</summary>
    public static readonly TimeSpan LeftoversKeptFor = TimeSpan.FromDays(30);

    /// <summary>The longest introduction of an applicant.</summary>
    public const int IntroductionMaxLength = 200;

    /// <summary>The most applications one person sends within <see cref="Window"/> (decision C33).</summary>
    public const int AppliedPerWindow = 20;

    /// <summary>How often a person who withdrew can apply to the same listing, counting the first time.</summary>
    public const int ApplicationsPerListing = 3;
}
