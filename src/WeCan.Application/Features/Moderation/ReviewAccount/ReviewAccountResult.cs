using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Photos;

namespace WeCan.Application.Features.Moderation.ReviewAccount;

/// <summary>The outcome of opening an account. Contains no HTTP types.</summary>
public abstract record ReviewAccountResult
{
    private ReviewAccountResult() { }

    /// <summary>The account with its history and photos.</summary>
    public sealed record Found(AccountReview Account, IReadOnlyList<ReviewedPhoto> Photos) : ReviewAccountResult;

    /// <summary>There is no such account.</summary>
    public sealed record NotFound : ReviewAccountResult;

    /// <summary>Somebody else has to look at this account.</summary>
    public sealed record ConflictOfInterest : ReviewAccountResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : ReviewAccountResult;
}
