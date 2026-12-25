using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Application.Features.Users.ProveAccount;

/// <summary>Opens the account page after a correct password. No device is signed in.</summary>
/// <remarks>It counts toward the limits of the sign-in page, so the page gives nobody more guesses.</remarks>
public sealed class ProveAccountHandler(PasswordGate gate, AccountPageOpening page)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="login">The email address or phone number, as typed.</param>
    /// <param name="password">The password.</param>
    /// <param name="clientAddress">The network address of the browser, for the limits.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<AccountPageResult> HandleAsync(string? login, string? password, string clientAddress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await gate.CheckAsync(login, password, clientAddress, cancellationToken) switch
        {
            PasswordGateResult.Accepted accepted => await page.ShowAsync(
                new ProvenAccount(accepted.Account.UserId, accepted.Account.CredentialStamp), cancellationToken),
            PasswordGateResult.Rejected => new AccountPageResult.NotProven(),
            PasswordGateResult.Limited limited => new AccountPageResult.Limited(limited.RetryAfter),
            _ => throw new InvalidOperationException("Unexpected password result.")
        };
    }
}
