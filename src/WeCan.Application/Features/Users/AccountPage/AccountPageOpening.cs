using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.AccountPage;

/// <summary>
/// Opens the account page for a person who proved who they are, and accepts the proof back with the next step.
/// </summary>
public sealed class AccountPageOpening(IAccountPageVisits visits, TimeProvider clock)
{
    /// <summary>Opens the page. Returns null when the account is deleted.</summary>
    /// <param name="account">The account and how it was proven.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<AccountPageVisit?> OpenAsync(ProvenAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (await visits.FindStandingAsync(account.UserId, cancellationToken) is not { } standing)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var token = DeviceSessions.NewSelectionToken();
        await visits.CreateAsync(account.UserId, token, account.CredentialStamp, now,
            now + AccountPageRules.VisitLifetime, cancellationToken);
        return new AccountPageVisit(token, standing);
    }

    /// <summary>The page as a result, or a refused proof when the account is gone.</summary>
    internal async Task<AccountPageResult> ShowAsync(ProvenAccount account, CancellationToken cancellationToken) =>
        await OpenAsync(account, cancellationToken) is { } visit
            ? new AccountPageResult.Opened(visit) : new AccountPageResult.NotProven();

    /// <summary>Uses up the proof that a form of the page sent back. Returns null when it no longer counts.</summary>
    internal async Task<ProvenAccount?> AcceptAsync(string? token, CancellationToken cancellationToken) =>
        DeviceSessions.IsWellFormedSelectionToken(token)
            ? await visits.UseAsync(token!, clock.GetUtcNow(), cancellationToken) : null;
}
