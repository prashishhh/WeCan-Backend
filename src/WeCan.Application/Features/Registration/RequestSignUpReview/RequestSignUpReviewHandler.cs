using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Registration.RequestSignUpReview;

/// <summary>Sends the words of a person whose sign-up was stopped to the team.</summary>
/// <remarks>The person proved that the contact is theirs, so nobody can test the contacts of other people here.</remarks>
public sealed class RequestSignUpReviewHandler(ICurrentRegistration caller, ISignUpReviews reviews)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="explanation">What the team should know.</param>
    /// <param name="cancellationToken">Cancels the request before it is saved.</param>
    public async Task<RequestSignUpReviewResult> HandleAsync(string? explanation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new RequestSignUpReviewResult.VerificationRequired();
        }

        return AppealText.TryCreate(explanation) is { } words
            ? await reviews.AskAsync(access, words, cancellationToken)
            : new RequestSignUpReviewResult.Invalid();
    }
}
