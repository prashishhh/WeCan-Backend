using WeCan.Application.Features.Moderation.BanRecords;

namespace WeCan.Application.Features.Moderation.GetSignUpReview;

/// <summary>The outcome of opening a match with a banned person. Contains no HTTP types.</summary>
public abstract record GetSignUpReviewResult
{
    private GetSignUpReviewResult() { }

    /// <summary>It waits, and the caller may read it.</summary>
    public sealed record Found(SignUpReview Review) : GetSignUpReviewResult;

    /// <summary>Nothing waits under this identifier, or somebody else on the team has to look at it.</summary>
    public sealed record NotFound : GetSignUpReviewResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetSignUpReviewResult;
}
