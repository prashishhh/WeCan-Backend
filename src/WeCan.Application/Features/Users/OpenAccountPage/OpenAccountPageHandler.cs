using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Users.OpenAccountPage;

/// <summary>Opens the account page for a browser that comes back from Google or Apple.</summary>
/// <remarks>
/// Only an identity that is linked to an account opens it. Unlike the sign-in page, this one starts no sign-up and links
/// nothing, so a person without an account leaves no trace.
/// </remarks>
public sealed class OpenAccountPageHandler(IExternalSignInTickets tickets, IExternalAccounts accounts,
    IVerificationHasher hasher, AccountPageOpening page, TimeProvider clock)
{
    /// <summary>Runs the operation. Returns null when the browser brought no usable ticket.</summary>
    /// <param name="ticket">The single-use ticket of the provider's callback, or null.</param>
    /// <param name="requestBinding">The digest of the address the ticket was issued for.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<AccountPageResult?> HandleAsync(string? ticket, byte[] requestBinding,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestBinding);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ExternalSignInRules.IsWellFormedSecret(ticket)
            || await tickets.ConsumeAsync(hasher.ExternalTicketVerifier(ticket!), requestBinding, clock.GetUtcNow(),
                cancellationToken) is not { } identity)
        {
            return null;
        }

        return await accounts.FindLinkedAsync(identity, cancellationToken) is { } userId
            ? await page.ShowAsync(new ProvenAccount(userId, CredentialStamp: null), cancellationToken)
            : new AccountPageResult.NotProven();
    }
}
