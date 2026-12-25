namespace WeCan.Domain.Features.Moderation;

/// <summary>
/// What a manager decides about a match with a banned person. The first two values match <c>sign_up_reviews.answer</c>;
/// the end of a ban removes the review with everything that was kept.
/// </summary>
public enum SignUpReviewAnswer : short
{
    /// <summary>The contact belongs to somebody else now. Its code is removed.</summary>
    DifferentPerson = 1,

    /// <summary>The match stays, and a stopped sign-up stays stopped.</summary>
    MatchStays = 2,

    /// <summary>The ban itself ends, and every code of it is removed.</summary>
    BanEnds = 3
}
