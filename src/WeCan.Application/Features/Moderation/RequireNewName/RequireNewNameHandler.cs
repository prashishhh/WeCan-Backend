using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Moderation.RequireNewName;

/// <summary>
/// Takes a display name or username away that breaks a rule. Others see a placeholder until the person chose a new one.
/// </summary>
public sealed class RequireNewNameHandler(ICurrentStaff caller, IAccountRestrictions restrictions,
    IModerationEmailSender emails, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="command">The account, the broken rule and why.</param>
    /// <param name="name">The code of the name: display_name or username.</param>
    /// <param name="cancellationToken">Cancels the decision before it is saved.</param>
    public async Task<DecisionResult> HandleAsync(AccountActionCommand command, string? name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (NameChangeRules.ParseKind(name) is not { } kind)
        {
            return new DecisionResult.Invalid("name");
        }

        var (action, invalid) = command.Check(access, clock.GetUtcNow());
        if (action is null)
        {
            return new DecisionResult.Invalid(invalid!);
        }

        var outcome = await restrictions.RequireNewNameAsync(action, kind, cancellationToken);
        if (outcome is DecisionOutcome.Done { Email: { } email })
        {
            // Committed: the notice goes out even if the dashboard has gone.
            await emails.SendModerationNoticeAsync(email, new ModerationNotice.NewNameRequired(kind, action.Rule),
                CancellationToken.None);
        }

        return DecisionResult.From(outcome);
    }
}
