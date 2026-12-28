using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Notifications.ListNotifications;

/// <summary>Lists what happened to the caller's requests, plans and groups.</summary>
/// <remarks>The feature that owns the plan, community or listing names it, by the rules of its own page.</remarks>
public sealed class ListNotificationsHandler(ICurrentCaller caller, INotifications notifications,
    NotificationSubjects subjects)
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

        if (await notifications.ListAsync(account.UserId, request, cancellationToken) is not { } found)
        {
            return new ListNotificationsResult.NotEligible();
        }

        var named = await subjects.FindAsync(account.UserId, found.Page.Items, cancellationToken);
        return new ListNotificationsResult.Found(new Page<NotificationView>(
            [.. found.Page.Items.Select(item => new NotificationView(item, named.GetValueOrDefault(item.Id)))],
            found.Page.Next), found.Unread);
    }
}
