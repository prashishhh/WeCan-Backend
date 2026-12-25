using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.BanAccount;

/// <summary>
/// Bans an account for good. Only a manager decides this (decision C37), with a code from the authenticator app that is
/// at most ten minutes old.
/// </summary>
public sealed class BanAccountHandler(ICurrentStaff caller, IAccountRestrictions restrictions,
    IModerationEmailSender emails, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<DecisionResult> HandleAsync(AccountActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new DecisionResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        if (!StaffRules.IsConfirmed(access.ConfirmedAt, now))
        {
            return new DecisionResult.ConfirmationRequired();
        }

        var (action, invalid) = command.Check(access, now);
        if (action is null)
        {
            return new DecisionResult.Invalid(invalid!);
        }

        var outcome = await restrictions.BanAsync(action, cancellationToken);
        if (outcome is DecisionOutcome.Done { Email: { } email })
        {
            // Committed: the notice goes out even if the dashboard has gone.
            await emails.SendModerationNoticeAsync(email, new ModerationNotice.Banned(action.Rule),
                CancellationToken.None);
        }

        return DecisionResult.From(outcome);
    }
}
