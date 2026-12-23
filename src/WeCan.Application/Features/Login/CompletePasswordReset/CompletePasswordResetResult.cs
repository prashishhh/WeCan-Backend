using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Application.Features.Login.CompletePasswordReset;

/// <summary>The outcome of setting a new password with a reset token.</summary>
public abstract record CompletePasswordResetResult
{
    private CompletePasswordResetResult() { }

    /// <summary>The password changed and every device of the account was signed out.</summary>
    public sealed record Completed : CompletePasswordResetResult;

    /// <summary>
    /// The token is unknown, already used, replaced or expired, or the account is no longer active. The person
    /// starts again with a new code.
    /// </summary>
    public sealed record InvalidOrExpiredToken : CompletePasswordResetResult;

    /// <summary>The password breaks a published rule. The token stays usable until it expires.</summary>
    /// <param name="Problem">Which rule.</param>
    public sealed record PasswordRejected(PasswordProblem Problem) : CompletePasswordResetResult;

    /// <summary>The request was malformed, such as a missing password.</summary>
    public sealed record Invalid : CompletePasswordResetResult;
}
