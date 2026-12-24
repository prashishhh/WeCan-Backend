namespace WeCan.Application.Features.Staff.ConfirmStaffIdentity;

/// <summary>The outcome of confirming with a new code. Contains no HTTP types.</summary>
public abstract record ConfirmStaffIdentityResult
{
    private ConfirmStaffIdentityResult() { }

    /// <summary>Sensitive actions work until this time.</summary>
    public sealed record Confirmed(DateTimeOffset Until) : ConfirmStaffIdentityResult;

    /// <summary>The code is wrong or was used before.</summary>
    public sealed record WrongCode : ConfirmStaffIdentityResult;

    /// <summary>Too many codes were tried in this session.</summary>
    public sealed record Limited(TimeSpan RetryAfter) : ConfirmStaffIdentityResult;

    /// <summary>No member of the team is signed in.</summary>
    public sealed record Forbidden : ConfirmStaffIdentityResult;
}
