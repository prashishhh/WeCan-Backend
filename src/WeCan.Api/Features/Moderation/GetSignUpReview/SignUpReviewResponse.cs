using WeCan.Api.Features.Moderation.ReviewAccount;
using WeCan.Application.Features.Moderation.BanRecords;

namespace WeCan.Api.Features.Moderation.GetSignUpReview;

/// <summary>A match with a banned person that waits for a manager. It holds no contact and no name.</summary>
/// <param name="ReviewId">The match.</param>
/// <param name="AccountId">
/// The new account that has the phone number of a banned person, which works as usual. Null when a sign-up was stopped and
/// no account exists.
/// </param>
/// <param name="Matched">
/// What matched: google, apple, email or phone. A phone number may belong to a new person by now.
/// </param>
/// <param name="Ban">The ban of the earlier account.</param>
/// <param name="KeptUntil">When the match is forgotten, in UTC.</param>
/// <param name="Explanation">What the person wrote, or null for a new account.</param>
/// <param name="SentAt">Since when it waits, in UTC.</param>
/// <param name="DueAt">Until when the team should have answered, in UTC.</param>
/// <param name="BannedBy">The name of who banned the earlier account, or null.</param>
/// <param name="Reason">Why, in the words written for the team, or null.</param>
/// <param name="WasOwnDecision">
/// Whether the caller banned the earlier account. Another manager then answers a stopped sign-up, if there is one.
/// </param>
public sealed record SignUpReviewResponse(Guid ReviewId, Guid? AccountId, IReadOnlyList<string> Matched,
    AccountRestrictionResponse Ban, DateTimeOffset KeptUntil, string? Explanation, DateTimeOffset SentAt,
    DateTimeOffset DueAt, string? BannedBy, string? Reason, bool WasOwnDecision)
{
    /// <summary>Maps the application's review to the contract.</summary>
    internal static SignUpReviewResponse From(SignUpReview review) => new(review.Id, review.AccountId, review.Matched,
        AccountRestrictionResponse.From(review.Ban), review.KeptUntil, review.Explanation, review.SentAt, review.DueAt,
        review.BannedBy, review.Reason, review.WasOwnDecision);
}
