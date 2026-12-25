using WeCan.Application.Features.Login.StartPasswordReset;

namespace WeCan.Application.Features.Users.SendAccountCode;

/// <summary>
/// Sends a code to the account's own email address or phone, for people who open the account page without a password.
/// </summary>
/// <remarks>
/// It is the code of a password reset, so both share one limit for each address or number, and neither tells whether an
/// account exists.
/// </remarks>
public sealed class SendAccountCodeHandler(StartPasswordResetHandler codes)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="login">The email address or phone number, as typed.</param>
    /// <param name="cancellationToken">Cancels the request before the code is stored.</param>
    public Task<StartPasswordResetResult> HandleAsync(string? login, CancellationToken cancellationToken) =>
        codes.HandleAsync(new StartPasswordResetCommand(login), cancellationToken);
}
