using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Now.ListNowInvitations;

/// <summary>Lists the invitations the caller received, or those they sent, for sessions that still run.</summary>
public sealed class ListNowInvitationsHandler(ICurrentCaller caller, IFeatureSwitches switches,
    INowInvitations invitations, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="direction"><c>received</c> or <c>sent</c>.</param>
    /// <param name="cursor">The cursor of the page before, or null for the first page.</param>
    /// <param name="limit">The wanted page size, or null for the default.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<ListNowInvitationsResult> HandleAsync(string? direction, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ListNowInvitationsResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.Now))
        {
            return new ListNowInvitationsResult.NotFound();
        }

        RequestDirection? wanted = direction switch
        {
            "received" => RequestDirection.Received,
            "sent" => RequestDirection.Sent,
            _ => null
        };
        if (wanted is not { } known || PageRequest.TryCreate(cursor, limit) is not { } request)
        {
            return new ListNowInvitationsResult.Invalid();
        }

        var page = await invitations.ListAsync(account.UserId, known, request, clock.GetUtcNow(), cancellationToken);
        return page is null ? new ListNowInvitationsResult.NotEligible() : new ListNowInvitationsResult.Found(page);
    }
}
