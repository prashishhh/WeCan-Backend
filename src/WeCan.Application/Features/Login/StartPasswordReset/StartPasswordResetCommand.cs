namespace WeCan.Application.Features.Login.StartPasswordReset;

/// <summary>A request for a password reset code.</summary>
/// <param name="Login">The email address or international phone number the person signs in with, as typed.</param>
public sealed record StartPasswordResetCommand(string? Login)
{
    /// <summary>Keeps the typed contact out of any log line that formats the command.</summary>
    public override string ToString() => nameof(StartPasswordResetCommand);
}
