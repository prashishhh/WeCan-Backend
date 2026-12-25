namespace WeCan.Domain.Features.Moderation;

/// <summary>
/// Where the appeal against a restriction in force stands. An accepted one ends the restriction, so it is not listed.
/// Values match <c>wecan.restriction_in_force</c>.
/// </summary>
public enum AppealState : short
{
    /// <summary>Nobody appealed yet.</summary>
    None = 0,

    /// <summary>It waits for the team.</summary>
    Waiting = 1,

    /// <summary>The team looked at it again, and the restriction stays.</summary>
    Refused = 2
}
