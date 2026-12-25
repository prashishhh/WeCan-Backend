namespace WeCan.Api.Features.Moderation.DecideSignUpReview;

/// <summary>The answer of a manager to a match with a banned person.</summary>
/// <param name="Answer">
/// different_person when the contact belongs to somebody else now, match_stays, or ban_ends to end the ban itself.
/// </param>
/// <param name="Reason">Why, up to 500 characters. Only the team reads it.</param>
public sealed record DecideSignUpReviewRequest(string? Answer, string? Reason);
