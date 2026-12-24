using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.LiftAccountRestriction;

/// <summary>
/// Ends a suspension early, or takes a ban back. Taking a ban back needs what banning needs: a manager and a recent
/// code.
/// </summary>
public sealed class LiftAccountRestrictionHandler(ICurrentStaff caller, IAccountRestrictions restrictions,
    IModerationEmailSender emails, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<DecisionResult> HandleAsync(Guid userId, string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        if (StaffDecision.TryCreate(access, reason, now) is not { } decision)
        {
            return new DecisionResult.Invalid("reason");
        }

        var mayEndBan = access.IsManager && StaffRules.IsConfirmed(access.ConfirmedAt, now);
        switch (await restrictions.LiftAsync(userId, mayEndBan, decision, cancellationToken))
        {
            case DecisionOutcome.BanStays:
                return access.IsManager ? new DecisionResult.ConfirmationRequired() : new DecisionResult.Forbidden();
            case DecisionOutcome.Done { Email: { } email }:
                // Committed: the notice goes out even if the dashboard has gone.
                await emails.SendModerationNoticeAsync(email, new ModerationNotice.RestrictionEnded(),
                    CancellationToken.None);
                return new DecisionResult.Decided();
            case var outcome:
                return DecisionResult.From(outcome);
        }
    }
}
