# Discovery D3 — connections and notifications

Step D3 lets two people connect by request, and adds the notification list that every later feature uses. It follows sections 8, 13 and 14 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C12, C13, C24, C27 and C33. An accepted request opens the [chat](CHAT.md) of the two people.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| SendConnectionRequest | `POST /api/v1/connections/requests` `{"userId", "introduction"}` | 201 `{"requestId", "expiresAt"}` |
| ListConnectionRequests | `GET /api/v1/connections/requests?direction=received` or `sent` | 200 `{"items": [{"requestId", "person", "introduction", "sentAt", "expiresAt"}], "nextCursor"}` |
| AcceptConnectionRequest | `POST /api/v1/connections/requests/{requestId}/accept` | 200 `{"connectionId", "conversationId"}` |
| DeclineConnectionRequest | `POST /api/v1/connections/requests/{requestId}/decline` | 204 |
| CancelConnectionRequest | `POST /api/v1/connections/requests/{requestId}/cancel` | 204 |
| ListConnections | `GET /api/v1/connections` | 200 `{"items": [{"connectionId", "person", "conversationId", "connectedAt"}], "nextCursor"}` |
| RemoveConnection | `DELETE /api/v1/connections/{connectionId}` | 204 |
| ListNotifications | `GET /api/v1/notifications` | 200 `{"items": [...], "unreadCount", "nextCursor"}` |
| MarkNotificationRead | `PUT /api/v1/notifications/{notificationId}/read` | 204 |
| MarkNotificationsRead | `PUT /api/v1/notifications/read` `{"until"}` | 204 |

`person` holds `userId`, `displayName`, `username` and `photo`, the links to the main [photo](PHOTOS.md#opening-a-photo). All operations need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. Lists have [pages](SAFETY.md#lists-in-pages).

## Sending a request

The checks run in this order, and the first one that fails gives the answer:

| Check | Refused with |
| --- | --- |
| People is switched on | 404 `not_found` |
| Not the caller's own account | 400 `invalid_input` |
| The introduction is empty or has up to 200 characters, without a phone number, email address or link (C54) and without a [banned word](SAFETY.md#banned-words) | 400 `invalid_introduction`, `contact_details_not_allowed`, `text_not_allowed` |
| Both accounts are active and neither blocked the other | 404 `not_found` |
| The two are not connected yet | 409 `already_connected` with `connectionId` |
| No request between them waits, whoever sent it | 409 `request_already_waiting` with `requestId` and `direction` |
| The caller appears in People (C13) | 409 `profile_hidden` |
| The other person appears in People, and did not decline this caller twice (C12) | 404 `not_found` |
| 30 days have passed since a decline (C12) | 409 `request_too_soon` |
| Fewer than 20 requests in 24 hours (C33), and none to the same person in that time, also none that was taken back (C39) | 429 `rate_limited` with `Retry-After` |

- **One answer for every closed door.** A person who does not exist, is hidden, was suspended, blocked the caller or declined for good gives the same 404. Nothing tells the caller which it was.
- **No contact details.** A stranger reads the introduction before the two are connected, so it follows the rule of a [bio](DISCOVERY_PROFILE.md#rules-for-the-answers). After accepting they can write anything in the [chat](CHAT.md).
- **Two people who ask each other.** The second one is led to the waiting request and answers it. It is never accepted silently.
- **Three requests to one person a day** is a technical limit. Without it, sending and cancelling again and again could disturb someone.

## States

```text
pending → accepted → removed
        ↘ declined, cancelled, expired
```

- Only the person who was asked accepts or declines. Only the sender cancels. Everyone else gets 404 `not_found`.
- Repeating an action gives the same answer. Another action on a request that no longer waits gives 409 `request_closed`.
- A request expires after exactly 14 days. Every read and action compares the time itself, so a late cleanup changes nothing (tested one second before and at the limit).
- A decline and a removal are silent. The sender sees only that the request no longer waits.
- A hidden person can still answer. Hiding does not cancel a request that was already sent.
- A suspended, deactivated or leaving person disappears from both lists, and returns with their account.

## Blocking

A block ends the connection, closes the chat, cancels a waiting request and removes the notifications between the two people, all in the transaction of the block. A database trigger does this, so no way of adding a block can forget it. It calls `wecan.end_contact`, and each later step adds its own links to that function: invitations and applications.

A block, a request and an answer between the same two people take the same lock, so a block always wins (tested with both sent at once). Unblocking restores nothing.

## Notifications

| `type` | Told | `subjectId` | Taken back when |
| --- | --- | --- | --- |
| `connection_requested` | The person who was asked | The request | It is answered, cancelled or expires |
| `connection_accepted` | The sender | The connection | — |
| `connection_matched` | The one who [swiped](SWIPING.md) first | The connection | — |
| `now_invitation_received`, `now_invitation_accepted`, `now_ending`, `now_plan_cancelled` | See [WE CAN NOW](NOW.md#notifications) | The invitation or session | It is answered or over |
| `activity_requested`, `activity_accepted`, `activity_declined`, `activity_changed`, `activity_cancelled`, `activity_reminder`, `activity_invited`, `activity_place_hidden` | See [Activities](ACTIVITIES.md#notifications) | The activity | See there |
| `community_replied` | See [Communities](COMMUNITIES.md#notifications) | The post | See there |
| `community_approved`, `community_refused`, `community_requested`, `community_accepted`, `community_invited`, `community_role_changed` | See [Communities](COMMUNITIES.md#notifications) | The community | See there |
| `event_approved`, `event_refused`, `event_check_expired`, `event_registered`, `event_registration_removed`, `event_changed`, `event_updated`, `event_cancelled`, `event_reminder`, `event_place_hidden` | See [Events](EVENTS.md#notifications) | The event | See there |
| `opportunity_approved`, `opportunity_refused`, `opportunity_check_expired`, `opportunity_closing`, `application_received`, `application_accepted`, `application_declined` | See [Opportunities](OPPORTUNITIES.md#notifications) | The listing | See there |
| `event_cover_approved`, `event_cover_refused`, `community_cover_approved`, `community_cover_refused` | The person whose [cover](PHOTOS.md#covers) was checked | The event or community | — |
| `message_received` | The other person in a [chat](CHAT.md#notifications) | The chat | The chat is read to its end |
| `report_reviewed` | A person whose [report](REPORT_REVIEW.md) was answered | The report | — |
| `photo_approved`, `photo_refused` | The person whose [photo](PHOTOS.md#the-check-by-staff) was checked | The photo | — |
| `warning_received`, `content_removed` | The person a decision of staff is about | The [notice](REPORT_REVIEW.md#operations) | — |

- A notification names a record and never holds its text. What it shows is read again each time, see below.
- One about a blocked, suspended or deleted person is not listed or counted.
- `unreadCount` covers the whole list and stops at 100, so the app can show "99+".
- Notifications are kept for 90 days, a technical default.
- Later features add types. The app ignores one that it does not know.

### What a notification shows

| Member | Meaning |
| --- | --- |
| `notificationId`, `type`, `subjectId`, `createdAt`, `read` | What happened, to which record and when |
| `actor` | Who caused it: `userId`, the current `displayName` and `photo`. Null when nobody did. |
| `subject` | The plan, community or listing it is about: `type` (`activity`, `community`, `event` or `opportunity`), `id` and `title`. Null for every other type. |
| `changes` | For `activity_changed` and `event_changed`, what changed: `time`, `place`, `link` or `details`. Null for every other type and for older ones. |

- **The photo follows the rule of People.** It is the approved main photo as signed links of one hour. It is null without one, and while the person does not appear in [People](PEOPLE.md) for the caller. A photo that waits for staff or was refused is never sent (tested).
- **The feature that owns the subject names it.** It is asked at each read, by the rules of its own page. `subject` is null when the caller may not open that page now, or its feature is switched off. No reason is given, so a private, removed or cancelled plan shows no title to somebody who lost the right to see it (tested).
- **A reply** keeps the post in `subjectId`, and its `subject` is the community of the post.
- **On the phone nothing changes.** [Alerts](PHONE_ALERTS.md) hold no name and no title.

### Marking them as read

MarkNotificationRead takes one. MarkNotificationsRead takes all up to `until`, which is the `createdAt` of the newest one the app has shown, exactly as it was sent. One that arrives meanwhile is newer and stays unread. One that the list leaves out, such as from a suspended person, is not marked. A missing or wrong `until` gives 400. Repeating it changes nothing.

The important ones also reach the phone (C24), see [PHONE_ALERTS.md](PHONE_ALERTS.md).

### How an event becomes a notification

1. The feature saves an event in `outbox_events`, in the transaction of the action. An action that fails leaves no event, and one that succeeds always leaves it.
2. Every two seconds a background service turns the waiting events into notifications and removes them, in one transaction. A restart or an outage only delays them.
3. Events are handled in their order by one server at a time, so taking something back always comes after it. Each event makes at most one notification (tested with three servers at once).

A feature uses `Outbox.AddAsync` and `Outbox.WithdrawAsync` in its adapter, adds its kind to `NotificationKind`, and widens the two CHECK constraints in its migration. Making notifications also tells the connected phones of the people concerned, see [the live connection](CHAT.md#the-live-connection). An action with many recipients adds one event for each.

## Regular tidying

`DiscoveryCleanupService` runs hourly and calls every registered `IDiscoveryCleanup`, one per feature. A failure in one does not stop the others. In this step it expires unanswered requests and removes what is no longer needed, as listed below. It stops with the other jobs when RegistrationCleanup__Enabled is false.

## Reporting an introduction

The person who received a request can report it with `targetType` `connection_request`, also after declining it or blocking the sender. The report keeps a copy of the introduction. For anyone else, the request does not exist.

## Data

Migration `025_connections.sql` adds `connections`, `outbox_events`, `notifications` and the functions above. It only adds and widens, so an older API version keeps working beside it.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Request: both accounts, introduction, times | Asking to connect | The two people | 30 days after it was cancelled or expired |
| Declined request | Deciding whether the sender may ask again (C12) | Nobody | The introduction for 30 days, the rest while both accounts exist |
| Connection | Knowing who agreed to contact | The two people | 30 days after it ended |
| Event | Making a notification | Nobody | Seconds |
| Notification: kind, both accounts, record, time | Telling a person what happened | That person | 90 days |

The deletion of an account removes all of it, for both people, when it completes.

## Database roles

| Role | Connection string | Reaches |
| --- | --- | --- |
| `wecan_connections` | ConnectionStrings__WeCanConnections | Requests and connections, the names of people, whether a profile is visible. It adds events and cannot read them. |
| `wecan_notifications` | ConnectionStrings__WeCanNotifications | Events, notifications, display names and approved photos. It cannot add an event or read a request, plan, community or listing. |

Both learn that two people may not deal with each other only as a yes or no, never as a block. The API requires both while the token server is on. The grants are in [connections-role.sql](../../../tools/sql/connections-role.sql) and [notifications-role.sql](../../../tools/sql/notifications-role.sql), and [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts them.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 025, creates both roles and adds their connection strings to `.env` without changing other values. To send a request, switch People on in the local database as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). The other person needs an approved [photo](PHOTOS.md#local-testing) and a visible profile. The Postman collection's folder "14. Connections and notifications" shows the lists and the refusals that work today.

## Later

- Step D15 sends the important types to the phone.
