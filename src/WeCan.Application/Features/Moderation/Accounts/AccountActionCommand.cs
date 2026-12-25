using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.Accounts;

/// <summary>What a member of the team entered to warn, suspend or ban somebody.</summary>
/// <param name="UserId">The account.</param>
/// <param name="CaseId">The case it answers, or null.</param>
/// <param name="Rule">The code of the broken rule.</param>
/// <param name="Reason">Why, for the team only.</param>
public sealed record AccountActionCommand(Guid UserId, Guid? CaseId, string? Rule, string? Reason)
{
    /// <summary>Checks the fields. Returns the action, or the name of the first field that is not usable.</summary>
    internal (AccountAction? Action, string? InvalidField) Check(StaffAccess by, DateTimeOffset now)
    {
        if (ModerationRules.Rule(Rule) is not { } broken)
        {
            return (null, "rule");
        }

        return StaffDecision.TryCreate(by, Reason, now) is { } decision
            ? (new AccountAction(UserId, CaseId, broken, decision), null) : (null, "reason");
    }
}
