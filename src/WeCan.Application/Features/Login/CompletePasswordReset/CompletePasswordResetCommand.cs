namespace WeCan.Application.Features.Login.CompletePasswordReset;

/// <summary>A new password, with the reset token that allows setting it.</summary>
/// <param name="ResetToken">The single-use token from the code check.</param>
/// <param name="Password">The new password. Never logged, stored in plain text or returned.</param>
public sealed record CompletePasswordResetCommand(string? ResetToken, string? Password)
{
    /// <summary>Keeps the token and the password out of any log line that formats the command.</summary>
    public override string ToString() => nameof(CompletePasswordResetCommand);
}
