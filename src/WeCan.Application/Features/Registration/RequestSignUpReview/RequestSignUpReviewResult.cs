namespace WeCan.Application.Features.Registration.RequestSignUpReview;

/// <summary>The outcome of asking for a review. Contains no HTTP types.</summary>
public abstract record RequestSignUpReviewResult
{
    private RequestSignUpReviewResult() { }

    /// <summary>A review waits for a manager, this one or an earlier one.</summary>
    public sealed record Waiting : RequestSignUpReviewResult;

    /// <summary>The explanation is missing or not usable.</summary>
    public sealed record Invalid : RequestSignUpReviewResult;

    /// <summary>The credential of the draft is no longer valid.</summary>
    public sealed record VerificationRequired : RequestSignUpReviewResult;

    /// <summary>Nothing stops this sign-up.</summary>
    public sealed record NotNeeded : RequestSignUpReviewResult;

    /// <summary>A review was refused a short time ago.</summary>
    public sealed record Refused : RequestSignUpReviewResult;
}
