# Discovery design for review

**Proposed, 2026-12-24.** The [requirements](DISCOVERY_REQUIREMENTS.md) say what Discovery must do. This page proposes how to build it on the current architecture. No routes, tables or packages described here exist yet. Exact schemas are agreed in the plan and pull request of each step.

## 1. Mapping the client's guide to this backend

| The guide says | This backend uses |
| --- | --- |
| NestJS, TypeScript | ASP.NET Core on .NET 10, with the current four projects and one folder per operation |
| `src/modules/...` folders | `Features/<Feature>/<Operation>/` as in the coding standard |
| Socket.IO | SignalR, which is part of ASP.NET Core. Recorded as a decision before step D4. |
| Redis for cache, limits and jobs | PostgreSQL and background services, as in Module 1. Redis only if measurements show a need. |
| PostGIS | Not needed while areas are a list and no coordinates are stored. Reviewed with Places. |
| `snake_case` JSON | `camelCase` JSON, as in the current contract |
| Its own users and consents tables | The existing `users`, `user_profiles` and consent history |
| Existing React admin | None exists. See step D10. |

## 2. Features and ownership

Each feature owns its tables. Another feature uses them only through a published contract, as the coding standard requires.

| Feature | Owns |
| --- | --- |
| Profiles | Discovery profile, interests, intents, languages, areas, photos |
| Safety | Blocks, reports, and the shared rule for who may see whom |
| Connections | Requests and connections |
| Notifications | Notification list and the outbox |
| Chat | Conversations, members, messages, live delivery |
| Discovery | Feature switches, saved items, shared paging |
| Now | Sessions and invitations |
| Activities | Activities and memberships |

**One visibility rule.** Every list and detail needs the same check: both people eligible, the target visible, and no block in either direction. It lives in one database function owned by Safety, for example `wecan.can_discover(viewer, target)`, which returns only true or false. Roles of other features may execute it without reading blocks, birth dates or account rows. This follows the existing `user_has_password` function. Lists apply it inside the query, before ranking and paging, so page sizes never hint at hidden people. Its query plan is checked against representative data in D7.

**Database roles.** Each feature gets its own least-privilege role, as in Module 1. Connection pool sizes are set per role, because Module 1 already uses many connections.

## 3. Access

| Scope | Allows |
| --- | --- |
| `discovery:use` | Own Discovery profile, lists, requests, NOW, activities, saved items, notifications, blocks and reports |
| `chat:use` | Reading and sending messages, and the live connection |

Every operation has a named policy and checks the session and account as `/users/me` does today. The app asks for both scopes when it signs in. The acting person always comes from the token, never from the request.

## 4. Proposed API

Paths are relative to `/api/v1`. Errors are Problem Details with stable codes, as in [ERRORS.md](../../ERRORS.md).

| Step | Routes |
| --- | --- |
| D1 | `GET /discovery/profile` · `PUT /discovery/profile` · `PUT /discovery/profile/visibility` · `GET /discovery/interests` · `GET /discovery/areas?query=` · `GET /discovery/languages` |
| D2 | `GET /blocks` · `PUT /blocks/{userId}` · `DELETE /blocks/{userId}` · `POST /reports` |
| D3 | `POST /connections/requests` · `GET /connections/requests` · `POST /connections/requests/{requestId}/accept`, `/decline`, `/cancel` · `GET /connections` · `DELETE /connections/{connectionId}` · `GET /notifications` · `PUT /notifications/{notificationId}/read` |
| D4 | `GET /conversations` · `GET /conversations/{conversationId}/messages` · `POST /conversations/{conversationId}/messages` · `POST /conversations/{conversationId}/leave` · live connection at `/live` |
| D5 | `GET /discovery/features` · `GET /saved` · `PUT /saved/{type}/{id}` · `DELETE /saved/{type}/{id}` |
| D6 | `PUT /discovery/profile/photo` · `DELETE /discovery/profile/photo` |
| D7 | `GET /people` · `GET /people/{userId}` |
| D8 | `GET /now/me` · `POST /now/sessions` · `POST /now/sessions/{sessionId}/pause`, `/resume`, `/end` · `GET /now/sessions` · `POST /now/sessions/{sessionId}/invitations` · `GET /now/invitations` · `POST /now/invitations/{invitationId}/accept`, `/decline`, `/cancel` |
| D9 | `GET /activities` · `POST /activities` · `GET /activities/{activityId}` · `PUT /activities/{activityId}` · `POST /activities/{activityId}/publish`, `/cancel`, `/join`, `/leave` · `GET /activities/{activityId}/members` · `POST /activities/{activityId}/members/{userId}/accept`, `/decline`, `/remove` · `GET /activities/mine` |

**Lists.** The answer is `{"items": [], "nextCursor": null}`. The page size is 20 by default and 50 at most. The cursor is opaque and the order has a tiebreaker, so nothing repeats or is skipped when rows are equal.

| Status | Example codes |
| --- | --- |
| 400 | `invalid_input`, `contact_details_not_allowed` |
| 403 | `discovery_not_available` (the caller's own account is not eligible) |
| 404 | `not_found` for missing, hidden and blocked alike, and for a feature that is switched off |
| 409 | `profile_incomplete`, `request_already_waiting`, `request_closed`, `now_already_active`, `now_ended`, `activity_full`, `activity_started` |
| 429 | `rate_limited`, with Retry-After |

A request to someone who declined within the last 30 days must not reveal the decline. It gets the same answer as any person who cannot be contacted now.

## 5. Proposed tables

New tables follow the [agreed conventions](../registration/REGISTRATION_REQUIREMENTS.md#10-database-conventions--agreed): plural snake_case, UUID v7 keys, `timestamptz`, and `smallint` statuses with fixed values. Migrations continue from 020.

| Step | Table | Main rules in the database |
| --- | --- | --- |
| D1 | `areas` | Parent area, country code, English and Nepali names |
| D1 | `interests`, `languages` | Unique code, labels, active flag |
| D1 | `discovery_profiles` | One per user, area, bio, show-age flag, `visible_since` (empty means hidden) |
| D1 | `user_interests`, `user_intents`, `user_languages` | Unique per user and value |
| D2 | `blocks` | Unique pair, no blocking oneself |
| D2 | `reports` | Target type and id, reason, copied text, state, times |
| D3 | `connections` | The two user ids stored in a fixed order. A partial unique index allows one pending or accepted row per pair. |
| D3 | `notifications`, `outbox_events` | Index on recipient and time, and on unprocessed events |
| D4 | `conversations`, `conversation_members`, `messages` | One private chat per pair, one group chat per activity. Unique conversation, sender and client message id. |
| D5 | `saved_items` | Unique user, type and id. Checked again on every read. |
| D6 | `profile_photos` | Random storage key, size, type, screening state |
| D8 | `now_sessions` | A partial unique index allows one open session per user. Length at most 2 hours. |
| D8 | `now_invitations` | Unique session and sender |
| D9 | `activities`, `activity_members` | Capacity 2 to 50, end after start, unique activity and user |

The birth date stays in `user_profiles`. Discovery stores no copy of it and no calculated age.

## 6. Rules that need care

**Races.** The database decides, not the app:

- A connection request, a block and an acceptance for one pair take the same lock, so a block can never lose against an acceptance.
- Starting NOW closes the person's ended session and opens the new one in one transaction. The unique index is the last defence.
- Accepting a member locks the activity row, counts the accepted members and then writes.

**Expiry.** Every read and action compares the end time with the database clock. Background jobs only tidy up and send notices.

**Outbox.** An action and its event are saved in one transaction. A background service then creates the notification and the live update. It can repeat an event safely, because each event creates at most one notification per person.

**Live updates.** SignalR only delivers. PostgreSQL holds the truth, and the app reads what it missed after a reconnect. Three rules follow:

- Permission is checked on connecting, on joining a chat and on every send.
- Signing out a device, suspending an account, blocking someone or leaving a chat stops delivery at once. Tests cover each case.
- One server needs nothing more. A second server needs a shared channel between them, which is part of the D4 decision record.

**Consent.** Turning the profile on is recorded in the existing consent history with a new document type, `discovery`. Turning it off is recorded as a withdrawal.

**Deletion.** Each step that adds a table with personal data also extends the existing deletion job, its database grants and its tests, in the same pull request. Messages keep their text without an author, so the other person's chat still makes sense. This rule needs the legal check in question 9.

**Logs.** Bios, messages, notes, report text and search words never appear in logs. The live connection's token is kept out of logged addresses.

**Limits.** Starting values per person: 20 connection requests a day, 20 NOW invitations a day, 60 messages a minute, 10 reports a day, 5 new activities a day, 300 profile views an hour. They use the existing shared limits.

**Photos.** The server checks the real file type and size, re-encodes the image, removes location data, stores it under a random name and shows it only after screening. The storage service sits behind an interface, so tests need no account.

## 7. Build order

Steps are named D1 to D10, because "1A" and "1B" already mean registration steps here and something else in the client's guide. Each step is one pull request with its own page, tests, OpenAPI change and Postman folder.

| Step | Delivers | Guide's ticket | Needs |
| --- | --- | --- | --- |
| D1 | Discovery profile, interests, intents, languages and areas | F0-02 | Questions 1 and 2 |
| D2 | Block and report, and the shared visibility rule | F0-03 | D1 |
| D3 | Connection requests, notifications and the outbox | F0-04 | D2 |
| D4 | Text chat with live updates | F0-04 | D3 and a decision record for SignalR |
| D5 | Feature switches, paging rules and saved items | F0-05 | D2 |
| D6 | Profile photos | F0-02 | A storage service |
| D7 | People | 1A-01 | D3 to D5 |
| D8 | WE CAN NOW | 1A-02 | D7 |
| D9 | Activities with group chat | 1A-03 | D4 and D5 |
| D10 | Report review for staff, a "my Discovery" overview and launch checks | F0-03, 1A-04 | A named reviewer |

D6 can move without holding up the others. D10 must be done before public launch. It needs staff sign-in, which is currently planned with the [admin dashboard](../../ROADMAP.md#admin-dashboard-and-5e-deferred-built-last), so a small part of that work moves forward.

## 8. Testing

Each operation has a success test and a denial test against real PostgreSQL. The [acceptance scenarios](DISCOVERY_REQUIREMENTS.md#12-acceptance-scenarios) become tests in the step that delivers them. In addition:

- one shared set of visibility tests runs against every list and detail route: hidden, blocked in both directions, suspended, deactivated, pending deletion, deleted, and without a birth date;
- races run with parallel requests: the last seat, two NOW starts, two crossing requests, and a block against an acceptance;
- expiry is tested one second before and after the end time, with the cleanup job stopped;
- the database roles are checked to have no more access than listed.

## 9. Review before coding

1. Answer the [open questions](DISCOVERY_REQUIREMENTS.md#13-open-questions). Questions 1 and 2 come first.
2. Confirm the build order.
3. Approve the plan of D1 before its migration is written.
