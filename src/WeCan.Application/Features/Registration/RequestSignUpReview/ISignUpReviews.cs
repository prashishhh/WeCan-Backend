using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Registration.RequestSignUpReview;

/// <summary>Asks a manager to look at a sign-up that a ban stopped.</summary>
public interface ISignUpReviews
{
    /// <summary>
    /// Saves the request, compared with the contact that the caller's draft proved, and with nothing the caller sent.
    /// </summary>
    Task<RequestSignUpReviewResult> AskAsync(RegistrationAccess access, AppealText explanation,
        CancellationToken cancellationToken);
}
