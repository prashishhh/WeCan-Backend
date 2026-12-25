namespace WeCan.Domain.Features.Opportunities;

/// <summary>Where an application stands. The numbers are stored.</summary>
public enum ApplicationState
{
    /// <summary>It waits for the publisher.</summary>
    Pending = 1,

    /// <summary>The publisher accepted it, and the two people can write to each other.</summary>
    Accepted = 2,

    /// <summary>The publisher declined it. The person cannot apply to this listing again.</summary>
    Declined = 3,

    /// <summary>The applicant took it back, or a block, a closed account or staff ended it.</summary>
    Withdrawn = 4
}
