using WeCan.Application.Features.Login.SignIn;

namespace WeCan.Application.Features.Users.CancelAccountDeletion;

/// <summary>The choice to keep an account pending deletion, made on the sign-in page after a correct sign-in.</summary>
/// <param name="Token">The single-use token from the page.</param>
/// <param name="Device">The client, scopes and device kind of the sign-in that continues.</param>
public sealed record CancelAccountDeletionCommand(string? Token, SignInDevice Device)
{
    /// <summary>Keeps the token out of any log line that formats the command.</summary>
    public override string ToString() => nameof(CancelAccountDeletionCommand);
}
