using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.SuspendAccount;

/// <summary>Suspends an account for some days: hidden, signed out everywhere and unable to sign in.</summary>
public sealed class SuspendAccountHandler(ICurrentStaff caller, IAccountRestrictions restrictions,
    IModerationEmailSender emails, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="command">What the member of the team entered.</param>
    /// <param name="days">How long, from 1 to 90 days.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(AccountActionCommand command, int days,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (days is < 1 or > ModerationRules.MaxSuspensionDays)
        {
            return new DecisionResult.Invalid("days");
        }

        var now = clock.GetUtcNow();
        var (action, invalid) = command.Check(access, now);
        if (action is null)
        {
            return new DecisionResult.Invalid(invalid!);
        }

        var endsAt = now.AddDays(days);
        var outcome = await restrictions.SuspendAsync(action, endsAt, cancellationToken);
        if (outcome is DecisionOutcome.Done { Email: { } email })
        {
            // Committed: the notice goes out even if the dashboard has gone.
            await emails.SendModerationNoticeAsync(email, new ModerationNotice.Suspended(action.Rule, endsAt),
                CancellationToken.None);
        }

        return DecisionResult.From(outcome);
    }
}
