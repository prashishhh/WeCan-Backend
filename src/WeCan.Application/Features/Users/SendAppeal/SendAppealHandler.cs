using WeCan.Application.Features.Users.AccountPage;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Users.SendAppeal;

/// <summary>Asks the team to look at a suspension or ban again. There is one appeal for each.</summary>
public sealed class SendAppealHandler(IAccountPageVisits visits, AccountPageOpening page, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="token">The proof from the page.</param>
    /// <param name="text">What the person wrote.</param>
    /// <param name="cancellationToken">Cancels the request before it is saved.</param>
    public async Task<AccountPageResult> HandleAsync(string? token, string? text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (await page.AcceptAsync(token, cancellationToken) is not { } account)
        {
            return new AccountPageResult.Expired();
        }

        var appeal = AppealText.TryCreate(text);
        // Sent from two windows, or lifted a moment ago: the page then shows what is true now.
        var saved = appeal is not null
            && await visits.AppealAsync(account.UserId, appeal.Value, clock.GetUtcNow(), cancellationToken);
        if (await page.OpenAsync(account, cancellationToken) is not { } visit)
        {
            return new AccountPageResult.Expired();
        }

        return appeal is null ? new AccountPageResult.UnusableAppeal(visit)
            : saved ? new AccountPageResult.AppealSent(visit) : new AccountPageResult.Opened(visit);
    }
}
