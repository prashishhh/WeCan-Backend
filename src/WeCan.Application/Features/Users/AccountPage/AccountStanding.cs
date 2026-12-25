using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.AccountPage;

/// <summary>What a person who proved who they are learns about their own account.</summary>
/// <param name="Status">The state of the account.</param>
/// <param name="DeletesAt">When a requested deletion completes, or null.</param>
/// <param name="Restriction">The suspension or ban in force, or null.</param>
public sealed record AccountStanding(AccountStatus Status, DateTimeOffset? DeletesAt, OwnRestriction? Restriction)
{
    /// <summary>Whether the person may ask for the deletion now.</summary>
    public bool MayDelete => AccountPageRules.MayAskForDeletion(Status);
}

/// <summary>
/// A suspension or ban as the person sees it. Who decided, the reason written for the team and the reports are left out.
/// </summary>
/// <param name="Kind">Which of the two.</param>
/// <param name="Rule">The broken rule.</param>
/// <param name="StartedAt">Since when.</param>
/// <param name="EndsAt">When a suspension ends, or null for a ban.</param>
/// <param name="Appeal">Where their appeal stands.</param>
public sealed record OwnRestriction(RestrictionKind Kind, ReportReason Rule, DateTimeOffset StartedAt,
    DateTimeOffset? EndsAt, AppealState Appeal)
{
    /// <summary>The stable code of the rule.</summary>
    public string RuleCode => ReportCodes.Code(Rule);

    /// <summary>Whether the person can still appeal.</summary>
    public bool MayAppeal => Appeal == AppealState.None;

    /// <summary>Whether an appeal waits for the team.</summary>
    public bool AppealWaits => Appeal == AppealState.Waiting;
}

/// <summary>An open account page.</summary>
/// <param name="Token">
/// The single-use proof for the next step on the page. Returned once; only its hash is stored. It never signs in.
/// </param>
/// <param name="Standing">What the page shows.</param>
public sealed record AccountPageVisit(string Token, AccountStanding Standing)
{
    /// <summary>Keeps the token out of any log line that formats the visit.</summary>
    public override string ToString() => nameof(AccountPageVisit);
}
