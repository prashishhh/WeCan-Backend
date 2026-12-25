using WeCan.Application.Features.Moderation.BanRecords;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.DecideSignUpReview;

/// <summary>A manager decides whether a match with a banned person means anything.</summary>
/// <remarks>
/// Every answer touches a ban, so it needs what banning needs: a manager and a recent code. No answer changes the account
/// of the person who signed up. A manager who wants to act on that account does so on its own page, with a reason.
/// </remarks>
public sealed class DecideSignUpReviewHandler(ICurrentStaff caller, IBanRecords records, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="reviewId">The match.</param>
    /// <param name="answer">different_person, match_stays or ban_ends.</param>
    /// <param name="reason">Why, for the team only.</param>
    /// <param name="cancellationToken">Cancels the decision before it is saved.</param>
    public async Task<DecisionResult> HandleAsync(Guid reviewId, string? answer, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { IsManager: true } access)
        {
            return new DecisionResult.Forbidden();
        }

        if (BanRecordRules.Answer(answer) is not { } decided)
        {
            return new DecisionResult.Invalid("answer");
        }

        var now = clock.GetUtcNow();
        if (StaffDecision.TryCreate(access, reason, now) is not { } decision)
        {
            return new DecisionResult.Invalid("reason");
        }

        return StaffRules.IsConfirmed(access.ConfirmedAt, now)
            ? DecisionResult.From(await records.DecideAsync(reviewId, decided, decision, cancellationToken))
            : new DecisionResult.ConfirmationRequired();
    }
}
