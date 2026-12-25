using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Appeals;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.DecideAppeal;

/// <summary>Accepts an appeal, which ends the suspension or ban, or refuses it.</summary>
/// <remarks>
/// Somebody other than the person who restricted the account decides, as long as the team has somebody who may. An appeal
/// against a ban needs what banning needs: a manager and a recent code.
/// </remarks>
public sealed class DecideAppealHandler(ICurrentStaff caller, IAppeals appeals, IModerationEmailSender emails,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="appealId">The appeal.</param>
    /// <param name="accept">Whether the restriction ends.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision before it is saved.</param>
    public async Task<DecisionResult> HandleAsync(Guid appealId, bool? accept, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (accept is not { } accepted)
        {
            return new DecisionResult.Invalid("accept");
        }

        var now = clock.GetUtcNow();
        if (StaffDecision.TryCreate(access, reason, now) is not { } decision)
        {
            return new DecisionResult.Invalid("reason");
        }

        var mayDecideBan = access.IsManager && StaffRules.IsConfirmed(access.ConfirmedAt, now);
        switch (await appeals.DecideAsync(appealId, accepted, mayDecideBan, decision, cancellationToken))
        {
            case DecisionOutcome.BanStays:
                return access.IsManager ? new DecisionResult.ConfirmationRequired() : new DecisionResult.Forbidden();
            case DecisionOutcome.Done { Email: { } email }:
                // Committed: the notice goes out even if the dashboard has gone.
                await emails.SendModerationNoticeAsync(email, accepted ? new ModerationNotice.RestrictionEnded()
                    : new ModerationNotice.AppealRefused(), CancellationToken.None);
                return new DecisionResult.Decided();
            case var outcome:
                return DecisionResult.From(outcome);
        }
    }
}
