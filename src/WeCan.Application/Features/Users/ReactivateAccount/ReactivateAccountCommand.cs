using WeCan.Application.Features.Login.SignIn;

namespace WeCan.Application.Features.Users.ReactivateAccount;

/// <summary>The choice to reactivate a deactivated account, posted by the sign-in page.</summary>
/// <param name="Token">The choice token the page held, or null when it was missing.</param>
/// <param name="Device">The app and device that signs in once the account is active.</param>
public sealed record ReactivateAccountCommand(string? Token, SignInDevice Device)
{
    /// <summary>Keeps the token out of any log line that formats the command.</summary>
    public override string ToString() => nameof(ReactivateAccountCommand);
}
