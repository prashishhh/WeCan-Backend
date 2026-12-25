using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.ReviewAccount;

/// <summary>Shows an account with its past cases and decisions, without contacts or birth date.</summary>
public sealed class ReviewAccountHandler(ICurrentStaff caller, IAccountReviews accounts, IPhotoStorage storage,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<ReviewAccountResult> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new ReviewAccountResult.Forbidden();
        }

        return await accounts.OpenAsync(access.StaffId, userId, clock.GetUtcNow(), cancellationToken) switch
        {
            AccountReviewOutcome.Found found => new ReviewAccountResult.Found(found.Account,
                ReviewedPhoto.From(found.Account.Photos, storage)),
            AccountReviewOutcome.NotFound => new ReviewAccountResult.NotFound(),
            AccountReviewOutcome.ConflictOfInterest => new ReviewAccountResult.ConflictOfInterest(),
            _ => throw new InvalidOperationException("Unexpected account review outcome.")
        };
    }
}
