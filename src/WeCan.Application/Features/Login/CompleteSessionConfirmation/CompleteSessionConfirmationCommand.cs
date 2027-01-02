namespace WeCan.Application.Features.Login.CompleteSessionConfirmation;

/// <summary>Input for redeeming the code of a confirmation.</summary>
/// <param name="Code">The <c>confirmation_code</c> the app received at its return address.</param>
/// <param name="CodeVerifier">The PKCE verifier of the request that opened the sign-in page.</param>
public sealed record CompleteSessionConfirmationCommand(string? Code, string? CodeVerifier)
{
    /// <summary>Keeps both secrets out of any log line that formats the command.</summary>
    public override string ToString() => nameof(CompleteSessionConfirmationCommand);
}
