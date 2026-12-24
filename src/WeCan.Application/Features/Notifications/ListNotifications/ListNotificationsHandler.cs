using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Notifications.ListNotifications;

/// <summary>Lists what happened to the caller's requests, plans and groups.</summary>
public sealed class ListNotificationsHandler(ICurrentCaller caller, INotifications notifications)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListNotificationsResult> HandleAsync(string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListNotificationsResult.Forbidden();
        }

        if (PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListNotificationsResult.Invalid();
        }

        var found = await notifications.ListAsync(account.UserId, request, cancellationToken);
        return found is null
            ? new ListNotificationsResult.NotEligible()
            : new ListNotificationsResult.Found(found.Page, found.Unread);
    }
}
