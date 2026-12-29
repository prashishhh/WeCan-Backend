# 0005 — Deliver live updates with SignalR and PostgreSQL notifications

SignalR accepted by the owner on 2026-12-24 with the Discovery plan. The rest is proposed with step D4 and accepted when its pull request is merged. Typing added on 2026-12-29 (C55) · Owner — backend maintainers

## Context

[Chat](../features/discovery/DISCOVERY_REQUIREMENTS.md#12-chat) must arrive live while the app is open, and the app must read what it missed after a lost connection. The client's guide proposes Socket.IO, which belongs to another platform. The approved [design](../features/discovery/DISCOVERY_DESIGN.md) chose SignalR and left two questions to this record: how several API servers reach a phone that is connected to only one of them, and how a sign-out or a block silences an open connection.

## Decision

1. **SignalR, part of ASP.NET Core.** One hub at `/api/v1/live`. No package is added to the server. WebSockets only, so one connection stays with one server and no sticky routing is needed.
2. **Signals, never content.** The hub says that a chat or the notification list changed, with its identifier. The app reads the change through the normal routes, where every permission is checked again. The database stays the only truth, and a lost signal loses nothing. The one exception is typing: it is stored nowhere, so its signal carries the display name. It goes only to people who may read the person in that chat, which the database decides each time.
3. **PostgreSQL carries signals between servers.** A change calls `wecan.signal_live` in its own transaction, which uses `NOTIFY`. Each server listens on one connection. A signal is sent exactly when the change commits, and a change that fails sends none.
4. **The app says only that somebody types.** The hub has the one operation `typing`, which stores nothing and has no answer. Sending a message is a normal request, with its limits, errors and repeats.
5. **Access.** Connecting needs an access token with `chat:use`, in the `Authorization` header alone. A token in the address is refused, because addresses end up in logs. The connection ends when the token does, after 15 minutes at most, and the app connects again with a new one.
6. **Sign-out.** The device session is checked before every signal. A device that was signed out hears nothing more and is disconnected.

## Alternatives

| Option | Why not now |
| --- | --- |
| Redis between the servers | The usual choice for SignalR. It adds a service to pay for, secure and keep running, for signals that PostgreSQL can carry today. |
| Azure SignalR Service | Sends identifiers of accounts and chats to another provider, and costs money each month. |
| Sending the message text through the connection | Saves one request per message, but needs a second place that decides who may read what. |
| Asking the server every few seconds | Simple, but slow for the person and costly for the phone's battery and the database. |
| Server-sent events | One direction would be enough, but the app library and the reconnecting would be our own work. |

## Tradeoffs

- Each signal costs one session check per connected phone and one read by the app. That is fine for a launch in Nepal. If signals ever load the database, Redis can replace the channel behind `ILiveSignals` without a change to the app.
- Typing adds signals that no request would cause. One account is heard once every 2 seconds, and the app sends one about every 3.
- Each API server keeps one database connection open for listening. A connection pooler in transaction mode does not support `LISTEN`, so `WeCanChat` must connect directly.
- After a lost database connection the server tells every phone to read again, because signals sent meanwhile are gone.
- The Flutter package `signalr_netcore` sends the token in the header on iOS and Android. Its web version uses the address and would not connect. WeCan has no web app.

## Rollout

Migration 026 creates the function. The hub exists only while the token server is on. A load balancer in front of the API must allow WebSockets and keep an idle connection for more than 30 seconds, because the server sends a keep-alive every 15.

## Rollback

Remove the hub. The app then reads its lists when it is opened, and nothing is lost.
