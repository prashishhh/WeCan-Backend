using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WeCan.Api.Common;
using WeCan.Application.Features.Chat.SignalTyping;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Api.Features.Live;

/// <summary>The live connection of an open app. The server speaks, and the app says only that somebody types (decision 0005).</summary>
/// <remarks>
/// It says that something changed and never what. The app then reads the change through the normal routes, where every
/// permission is checked again. No text of a person passes through it, and no name but that of somebody who is typing.
/// </remarks>
[Authorize(Policy = Policies.UseChat)]
internal sealed class LiveHub(LiveConnections connections, ICurrentCaller caller,
    SignalTypingHandler signalTypingHandler, TimeProvider clock) : Hub
{
    /// <summary>The address of the connection.</summary>
    public const string Route = "/api/v1/live";

    /// <summary>Something changed. The app reads it again.</summary>
    public const string Changed = "changed";

    /// <summary>Signals may have been missed. The app reads everything it shows again.</summary>
    public const string Refresh = "refresh";

    /// <summary>
    /// The one message in both directions: the app says in which chat its person types, and the others hear who it is.
    /// </summary>
    public const string Typing = "typing";

    /// <summary>
    /// Tells the other people in a chat that the caller is typing. It has no answer: a message that comes too early, or for
    /// a chat that is closed or not the caller's, is passed over in silence.
    /// </summary>
    /// <param name="conversationId">The chat.</param>
    [HubMethodName(Typing)]
    public async Task SignalTypingAsync(Guid conversationId)
    {
        if (connections.TakeTypingTurn(Context.ConnectionId, clock.GetUtcNow()) is { } connection
            && !await signalTypingHandler.HandleAsync(connection.SessionId, connection.UserId, conversationId,
                Context.ConnectionAborted))
        {
            Context.Abort();
        }
    }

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
