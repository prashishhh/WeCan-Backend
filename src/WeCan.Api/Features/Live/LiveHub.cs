using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WeCan.Api.Common;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Api.Features.Live;

/// <summary>The live connection of an open app. The server speaks and the app only listens (decision 0005).</summary>
/// <remarks>
/// It says that something changed and never what, so no text or name passes through it. The app then reads the change
/// through the normal routes, where every permission is checked again.
/// </remarks>
[Authorize(Policy = Policies.UseChat)]
internal sealed class LiveHub(LiveConnections connections, ICurrentCaller caller) : Hub
{
    /// <summary>The address of the connection.</summary>
    public const string Route = "/api/v1/live";

    /// <summary>Something changed. The app reads it again.</summary>
    public const string Changed = "changed";

    /// <summary>Signals may have been missed. The app reads everything it shows again.</summary>
    public const string Refresh = "refresh";

    public override Task OnConnectedAsync()
    {
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            Context.Abort();
            return Task.CompletedTask;
        }

        connections.Add(new LiveConnection(Context.ConnectionId, account.UserId, account.SessionId, Context.Abort));
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
