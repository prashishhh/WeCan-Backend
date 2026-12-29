# Discovery D4 — text chat and live updates

Step D4 opens a chat when a connection request is accepted, and tells an open app what to read again. It follows sections 12 and 13 of the [requirements](DISCOVERY_REQUIREMENTS.md), decisions C10, C11, C23, C24, C27, C33 and C55, and [decision 0005](../../decisions/0005-live-updates.md). Text only: no photos, files, voice or calls.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| ListConversations | `GET /api/v1/conversations` | 200 `{"items": [conversation], "nextCursor"}`, the last active first |
| GetConversation | `GET /api/v1/conversations/{conversationId}` | 200 conversation |
| ReadMessages | `GET /api/v1/conversations/{conversationId}/messages?before=` or `after=` | 200 `{"items": [message], "hasMore"}` |
| SendMessage | `POST /api/v1/conversations/{conversationId}/messages` `{"clientMessageId", "text"}` | 200 message |
| DeleteMessage | `DELETE /api/v1/conversations/{conversationId}/messages/{messageId}` | 204 |
| MarkConversationRead | `PUT /api/v1/conversations/{conversationId}/read` `{"sequence"}` | 204 |
| MuteConversation | `PUT /api/v1/conversations/{conversationId}/mute` `{"muted"}` | 204 |
| LeaveConversation | `POST /api/v1/conversations/{conversationId}/leave` | 204 |

- A **conversation** holds `conversationId`, `kind` (`private` or `activity`), `person` with their photo, `activity` for the [group chat of an activity](ACTIVITIES.md#the-group-chat), `metThrough`, `lastMessage`, `unreadCount`, `canSend`, `closesAt`, `lastActivityAt` and `muted`.
- A **message** holds `messageId`, `sequence`, `senderId`, `senderName`, `text`, `sentAt` and `deleted`.

All operations need the scope `chat:use` and an account that may [use Discovery](DISCOVERY_PROFILE.md#who-may-use-it), and share a limit of 300 requests a minute. A chat the caller is not in gives the same 404 `not_found` as one that does not exist.

## When a private chat is open

Two people have one private chat, however they met (C10). Each reason to be in contact is a link, and the chat accepts messages while all of this is true:

- at least one link has not ended,
- neither person left,
- both accounts are active and neither blocked the other.

| Link | `metThrough` | Starts | Ends |
| --- | --- | --- | --- |
| Connection | `connection` | The request is accepted, in the same transaction | The connection is removed |
| [WE CAN NOW](NOW.md#the-chat) | `now_invitation` | The invitation is accepted | 24 hours after the session (C11) |
| [Application](OPPORTUNITIES.md#applications) | `application` | The application is accepted | Stays open |

- `canSend` is false for a closed chat, and sending gives 409 `conversation_closed`. The answer never says why, so nobody learns of a block or a suspension. Somebody who was blocked keeps seeing the names the other person had at that moment, so a new name does not reach them (tested).
- A closed chat stays readable for both, and its messages can be reported.
- `closesAt` is set when every open link has an end.
- Accepting a new request reopens the same chat with everything written before. Unblocking alone reopens nothing.

## Leaving

The chat disappears for the person who left, and closes for both. The other person keeps what was written. Leaving does not end a connection: a person who wants both removes the connection too. The chat returns when the two agree to be in contact again. An open group chat is left by leaving its activity (409 `leave_activity_first`).

## Sending once and in order

- The app creates a random `clientMessageId` for each message and repeats it on every attempt. A repeated message is stored once and gives the first answer, also when the chat closed in between.
- Every message gets the next `sequence` of its chat, without gaps. A member of a group after a block sees a gap where the other person wrote. The chat is locked while a message is added, so two at the same moment cannot share a number (tested with 20 at once).
- A block, a leaving member and a message take turns on that lock, so a block always wins (tested with both sent at once).
- One person sends at most 60 messages a minute (C33), counted across all servers. The next one gives 429 `rate_limited` with `Retry-After`.
- A text has up to 2,000 characters, keeps its line breaks, and holds no control or direction-changing characters. Otherwise it gives 400 `invalid_message`.
- The [banned-word filter](SAFETY.md#banned-words) does not run on chats (C23). A person reports a message instead.

## Deleting an own message

The sender deletes a message for everyone, at any time and also in a closed chat (C55).

- The text is gone from the database at once. The message keeps its place, sender and time, with `text` null and `deleted` true, also as `lastMessage`.
- `text` is also null with `deleted` false, when staff removed the message or the sender's account was deleted. The app shows "Message deleted" whenever `text` is null.
- A deleted message does not count as unread. When nothing else is unread, the notification and an alert that waits are taken back.
- Only the sender can do it. For anybody else, also the host of an activity, the answer is 404 `not_found`. Deleting again changes nothing.
- A message that is sent once more with the same `clientMessageId` does not come back.
- **A report made before keeps its copy** for staff. A message that was deleted before anybody reported it is gone, and reporting it gives 404. The person can still be reported and blocked.

## Muting a chat

`muted` turns the phone alerts about new messages in one chat off, on all phones of the caller (C55).

- Nobody else is told, and only the caller's own open devices hear that the chat changed.
- Messages still arrive in the app, with their unread count and notification.
- It counts at once, also for [an alert that waits](PHONE_ALERTS.md#how-an-alert-is-sent) and for the summary after quiet hours.
- It stays until the person changes it, also when they leave the chat and it returns.
- In the chat of an activity, alerts about the plan itself still arrive.
- Turned on again, a chat with unread messages gives its next alert after it was read, like any other.

## Reading

| App wants | Call |
| --- | --- |
| The newest messages | no `before` or `after` |
| Older ones, while scrolling up | `before` = the lowest `sequence` it has |
| What it missed | `after` = the highest `sequence` it has, until `hasMore` is false |

The items are always in the order they were written. MarkConversationRead moves the place the caller has read up to, never backwards. The other person is not told. Sending a message marks the chat as read.

## Notifications

A new message adds one `message_received` notification for each other person in the chat, whose `subjectId` is the chat. Later messages add no more until the chat was read to its end, which takes the notification back. It holds no text. It also [reaches the phone](PHONE_ALERTS.md), without the text.

## The live connection

The app opens a SignalR connection to `/api/v1/live` while it is in the foreground, with its access token in the `Authorization` header, WebSockets only and negotiation skipped.

| Message from the server | Meaning | The app |
| --- | --- | --- |
| `changed` `{"kind": "conversation", "id"}` | Something in this chat changed | Reads messages after its last `sequence`, and the chat |
| `changed` `{"kind": "message", "id"}` | This message was deleted by its sender | Empties it on the screen. A `conversation` signal follows for the chat |
| `changed` `{"kind": "notifications", "id": null}` | The notification list changed | Reads the list |
| `changed` `{"kind": "now", "id": null}` | The own session or an invitation of [WE CAN NOW](NOW.md#changes-while-the-app-is-open) changed | Reads `GET /now/me` and the invitations |
| `typing` `{"conversationId", "userId", "displayName"}` | This person is [typing](#typing) | Shows it for 5 seconds |
| `refresh` | Signals may have been missed | Reads everything it shows |

- After every connect the app reads what it shows, in this order: connect first, then read. Nothing falls between the two.
- A message on the screen may have been deleted meanwhile. So the app reads from the first one it shows, with `after` one below its `sequence`, and not only from the last.
- It ignores a `kind` it does not know.
- No text ever passes through this connection, and no name but that of somebody who is typing.
- It ends with its token, after 15 minutes at most. The app connects again with a new one.
- A device that was signed out hears nothing from that moment.
- Every phone is told on its own and in order. One that does not take its messages within 5 seconds is disconnected, and holds up nobody else.
- A phone with more than 100 changes waiting hears `refresh` once instead. A change that waits already is not sent twice.
- In a group, a message of somebody the listener blocked is signalled like any other, because the signal names only the chat. The app then finds nothing new.
- An account has at most 10 connections on one server. The oldest is closed first.

### Typing

While somebody writes, the app sends `typing` with the `conversationId` over the live connection, about every 3 seconds and not for each letter. It is the only thing the app sends there.

- Every other person in the chat hears it, on any server. The person's own devices do not.
- Nobody says that it ended. The app hides it 5 seconds after the last one, and at once when a message of that person arrives.
- It is never stored and never becomes a notification or an alert.
- It is passed over in silence when the chat is closed or not the caller's, and between two people with a block, also in a group. The app learns nothing from that.
- One account is heard once every 2 seconds on a server. What comes earlier is passed over.
- The device session is checked each time. A device that was signed out is disconnected.
- A phone with 100 changes waiting does not hear it.

## Reporting a message

The other member of a chat reports a message with `targetType` `message`, also after a block or when the chat is closed. The report keeps a copy of that one message with its sender and time. For everyone else, including its sender, the message does not exist. Nobody at WeCan reads a chat otherwise.

## Data

Migration `026_chat.sql` adds the tables and functions, and opens a chat for every connection that exists already. It only adds and widens. An older API version keeps working beside it, but a request accepted by that version gets no chat, so all servers are updated together.

Migration `061_chat_additions.sql` adds the mark of a deleted message, the choice to mute and three functions. An older API version keeps working beside it.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Conversation, links and members | Knowing who may write to whom | The people in it | All their accounts are deleted |
| Message: sender, text, time | The chat itself | The people in it | The sender deletes it, or their account is deleted |
| Muted: yes or no | Silence on the phone about one chat | That person | The account is deleted |

When an account is deleted for good, its messages lose their text and author and leave empty places, so the other person's own messages stay readable (C27). `person` is then null. With the second account the whole chat goes.

Texts are never written to a log.

## Database role

`wecan_chat` (ConnectionStrings__WeCanChat) adds and reads messages. It cannot change a text, open a chat, add a member, or give a chat a reason to stay open: only the role of the feature where both people agreed can. The function `delete_own_message` empties a message for it, and only for its sender. It learns that two people may not deal with each other as part of one yes or no. The API requires it while the token server is on. The grants are in [chat-role.sql](../../../tools/sql/chat-role.sql), and [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts them.

The connection string must lead to PostgreSQL directly and not through a pooler in transaction mode, because one connection per server listens for signals.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 026, creates the role and adds its connection string to `.env` without changing other values. The app must ask for the scope `chat:use` when signing in. Nobody can be connected before step D6 adds photos, so a real chat can be opened only from then on. The Postman collection's folder "15. Chat" shows the list and the refusals that work today.

## Later

- Step D14 calls `wecan.open_private_chat` with its own link.
- Step D10 shows a reported message to staff.
