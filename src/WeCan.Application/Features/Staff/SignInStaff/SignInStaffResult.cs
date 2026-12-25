namespace WeCan.Application.Features.Staff.SignInStaff;

/// <summary>The outcome of a staff sign-in. Contains no HTTP types.</summary>
public abstract record SignInStaffResult
{
    private SignInStaffResult() { }

    /// <summary>The session started. The bearer is shown this once.</summary>
    public sealed record SignedIn(string Token, DateTimeOffset ExpiresAt) : SignInStaffResult;

    /// <summary>The address, the password or the code is wrong. The answer does not say which.</summary>
    public sealed record InvalidCredentials : SignInStaffResult;

    /// <summary>Too many attempts for this address or from this network.</summary>
    public sealed record Limited(TimeSpan RetryAfter) : SignInStaffResult;
}
