namespace WeCan.Application.Features.Login.VerifyPasswordResetOtp;

/// <summary>The outcome of checking a reset code.</summary>
public abstract record VerifyPasswordResetOtpResult
{
    private VerifyPasswordResetOtpResult() { }

    /// <summary>The code was right. The token sets a new password once.</summary>
    /// <param name="ResetToken">The single-use reset token. Only a keyed verifier of it is stored.</param>
    /// <param name="ExpiresAt">When the token stops working.</param>
    public sealed record Verified(string ResetToken, DateTimeOffset ExpiresAt) : VerifyPasswordResetOtpResult
    {
        /// <summary>Keeps the token out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Verified);
    }

    /// <summary>
    /// The code was wrong, used up or expired, or the reset request does not exist. These cases share one answer, so
    /// a guessed identifier reveals nothing.
    /// </summary>
    public sealed record InvalidOrExpiredCode : VerifyPasswordResetOtpResult;

    /// <summary>The request was malformed, such as a code that is not six digits.</summary>
    public sealed record Invalid : VerifyPasswordResetOtpResult;
}
