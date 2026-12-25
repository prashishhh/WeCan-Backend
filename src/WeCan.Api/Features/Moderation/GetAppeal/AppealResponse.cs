using WeCan.Api.Features.Moderation.ReviewAccount;
using WeCan.Application.Features.Moderation.Appeals;

namespace WeCan.Api.Features.Moderation.GetAppeal;

/// <summary>An appeal that waits for the team.</summary>
/// <param name="AppealId">The appeal.</param>
/// <param name="Person">Who asks.</param>
/// <param name="Restriction">The suspension or ban they ask about.</param>
/// <param name="Text">What they wrote.</param>
/// <param name="SentAt">When, in UTC.</param>
/// <param name="DueAt">Until when the team should have answered, in UTC.</param>
/// <param name="DecidedBy">The name of who restricted the account, or null.</param>
/// <param name="Reason">Why, in the words written for the team, or null.</param>
/// <param name="WasOwnDecision">
/// Whether the caller restricted the account. Somebody else then decides about the appeal, if the team has somebody.
/// </param>
public sealed record AppealResponse(Guid AppealId, ReviewedPersonResponse Person,
    AccountRestrictionResponse Restriction, string Text, DateTimeOffset SentAt, DateTimeOffset DueAt,
    string? DecidedBy, string? Reason, bool WasOwnDecision)
{
    /// <summary>Maps the application's appeal to the contract.</summary>
    internal static AppealResponse From(Appeal appeal) => new(appeal.Id, ReviewedPersonResponse.From(appeal.Person),
        AccountRestrictionResponse.From(appeal.Restriction), appeal.Text, appeal.SentAt, appeal.DueAt,
        appeal.DecidedBy, appeal.Reason, appeal.WasOwnDecision);
}
