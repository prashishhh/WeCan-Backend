namespace WeCan.Application.Features.Safety.BlockUser;

/// <summary>The outcome of blocking a person. Contains no HTTP types.</summary>
public abstract record BlockUserResult
{
    private BlockUserResult() { }

    /// <summary>The person is blocked.</summary>
    public sealed record Blocked : BlockUserResult;

    /// <summary>The caller named their own account. Nothing changed.</summary>
    public sealed record Oneself : BlockUserResult;

    /// <summary>No such account exists. Nothing changed.</summary>
    public sealed record NotFound : BlockUserResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : BlockUserResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : BlockUserResult;
}
