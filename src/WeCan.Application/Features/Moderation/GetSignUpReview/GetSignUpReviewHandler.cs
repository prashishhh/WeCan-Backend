using WeCan.Application.Features.Moderation.BanRecords;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetSignUpReview;

/// <summary>Opens a match with a banned person from the waiting list.</summary>
public sealed class GetSignUpReviewHandler(ICurrentStaff caller, IBanRecords records, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetSignUpReviewResult> HandleAsync(Guid reviewId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new GetSignUpReviewResult.Forbidden();
        }

        return await records.OpenAsync(access.StaffId, reviewId, clock.GetUtcNow(), cancellationToken) is { } review
            ? new GetSignUpReviewResult.Found(review)
            : new GetSignUpReviewResult.NotFound();
    }
}
