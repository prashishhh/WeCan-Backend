namespace WeCan.Domain.Features.Moderation;

/// <summary>Where the review of a stopped sign-up stands. Values match <c>wecan.ban_match</c>.</summary>
public enum SignUpReviewState : short
{
    /// <summary>Nobody asked for one yet.</summary>
    None = 0,

    /// <summary>It waits for a manager.</summary>
    Waiting = 1,

    /// <summary>It was refused, and it is too early to ask again.</summary>
    Refused = 2
}
