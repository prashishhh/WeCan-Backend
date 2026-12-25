namespace WeCan.Application.Features.Users.AccountPage;

/// <summary>
/// The outcome of a step on the account page. The steps share it, because the page answers all of them in the same way.
/// Contains no HTTP types.
/// </summary>
public abstract record AccountPageResult
{
    private AccountPageResult() { }

    /// <summary>The person proved who they are, and sees their account.</summary>
    public sealed record Opened(AccountPageVisit Visit) : AccountPageResult;

    /// <summary>
    /// The person did not prove who they are. An unknown address, a wrong password and an identity without an account
    /// look the same.
    /// </summary>
    public sealed record NotProven : AccountPageResult;

    /// <summary>The code was wrong, used up or expired.</summary>
    public sealed record CodeRejected : AccountPageResult;

    /// <summary>Too many attempts. Nothing was checked.</summary>
    /// <param name="RetryAfter">How long to wait.</param>
    public sealed record Limited(TimeSpan RetryAfter) : AccountPageResult;

    /// <summary>The proof was used or has expired. Nothing changed.</summary>
    public sealed record Expired : AccountPageResult;

    /// <summary>The person did not confirm the deletion. Nothing changed.</summary>
    public sealed record NotConfirmed(AccountPageVisit Visit) : AccountPageResult;

    /// <summary>The deletion is scheduled and every device signed out.</summary>
    /// <param name="DeletesAt">When it completes.</param>
    public sealed record DeletionScheduled(DateTimeOffset DeletesAt) : AccountPageResult;

    /// <summary>The deletion is cancelled. A suspension or ban that was in force still is.</summary>
    /// <param name="Restricted">Whether one is in force.</param>
    public sealed record Kept(bool Restricted) : AccountPageResult;

    /// <summary>The appeal was empty or too long, or held unusable characters. Nothing changed.</summary>
    public sealed record UnusableAppeal(AccountPageVisit Visit) : AccountPageResult;

    /// <summary>The appeal is saved and waits for the team.</summary>
    public sealed record AppealSent(AccountPageVisit Visit) : AccountPageResult;
}
