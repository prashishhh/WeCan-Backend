namespace WeCan.Application.Features.Safety.UnblockUser;

/// <summary>The outcome of removing a block. Contains no HTTP types.</summary>
public abstract record UnblockUserResult
{
    private UnblockUserResult() { }

    /// <summary>The caller does not block the person, whether or not they did before.</summary>
    public sealed record Unblocked : UnblockUserResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : UnblockUserResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : UnblockUserResult;
}
