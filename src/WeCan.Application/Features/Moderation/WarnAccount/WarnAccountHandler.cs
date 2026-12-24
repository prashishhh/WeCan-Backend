using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.WarnAccount;

/// <summary>Warns a person that they broke a rule, inside the app and by email. Nothing else changes for them.</summary>
public sealed class WarnAccountHandler(ICurrentStaff caller, IAccountRestrictions restrictions,
    IModerationEmailSender emails, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<DecisionResult> HandleAsync(AccountActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        var (action, invalid) = command.Check(access, clock.GetUtcNow());
        if (action is null)
        {
            return new DecisionResult.Invalid(invalid!);
        }

        var outcome = await restrictions.WarnAsync(action, cancellationToken);
        if (outcome is DecisionOutcome.Done { Email: { } email })
        {
            // Committed: the notice goes out even if the dashboard has gone.
            await emails.SendModerationNoticeAsync(email, new ModerationNotice.Warned(action.Rule),
                CancellationToken.None);
        }

        return DecisionResult.From(outcome);
    }
}
