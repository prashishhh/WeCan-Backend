# Discovery design for review

**Approved on 2026-12-24 for all seven features.** The [requirements](DISCOVERY_REQUIREMENTS.md) say what Discovery must do and which decisions are confirmed. The [journeys](DISCOVERY_JOURNEYS.md) show it step by step. This page says how it is built. The [Discovery profile](DISCOVERY_PROFILE.md) (D1), [Safety](SAFETY.md) (D2), [connections and notifications](CONNECTIONS.md) (D3), [chat](CHAT.md) (D4), [staff accounts](STAFF_ACCOUNTS.md) and [report review](REPORT_REVIEW.md) (D10), [photos](PHOTOS.md) (D6), [People](PEOPLE.md) (D7), [WE CAN NOW](NOW.md) (D8), [Activities](ACTIVITIES.md) (D9), [Communities](COMMUNITIES.md) (D11), [Events](EVENTS.md) (D12), [Places](PLACES.md) (D13), [Opportunities](OPPORTUNITIES.md) (D14), [phone alerts](PHONE_ALERTS.md), the [first screen with My Discovery](DISCOVERY_HOME.md) and the [search](SEARCH.md) (D15) and the [feature switches and saved items](SHARED_PARTS.md) (D5) exist. The [launch checks](LAUNCH_CHECKS.md) (D16) looked at all of them together. The [review](MODULE_2_REVIEW.md) lists the nine corrections that followed.

## 1. Mapping the client's guide to this backend

| The guide says | This backend uses |
| --- | --- |
| NestJS, TypeScript | ASP.NET Core on .NET 10, with the current four projects |
| `src/modules/...` folders | `Features/<Feature>/<Operation>/` as in the coding standard |
| Socket.IO | SignalR, which is part of ASP.NET Core. See [decision 0005](../../decisions/0005-live-updates.md). |
| Redis for cache, limits and jobs | PostgreSQL and background services, as in Module 1. Redis only if measurements show a need. |
| PostGIS | Not needed while people choose an area. Venue coordinates are stored as plain numbers first. D13 did not need PostGIS either: the area of a place is found with outlines in plain PostgreSQL. |
| `snake_case` JSON | `camelCase` JSON, as in the current contract |
| Its own users and consents tables | The existing `users`, `user_profiles` and consent history |
| Existing React admin | None exists. See step D10. |

### Reused from Module 1

| Existing part | Used for |
| --- | --- |
| Access tokens and the session check on every request | Every Discovery route and the live connection |
| Scopes and named policies | Two new scopes |
| Shared request limits | Limits on requests, messages, posts and creation |
| Consent history | Consent to appear in Discovery |
| Account deletion job, deactivation and account states | Hiding and removing Discovery data |
| Least-privilege database roles | One role per new feature |
| Background services | Expiry, reminders and the outbox |
| Global error handling and Problem Details | All errors |

## 2. Features and ownership

Each feature owns its tables. Another feature uses them only through a published contract, as the coding standard requires.

| Feature | Owns |
| --- | --- |
| Profiles | Discovery profile, interests, intents, languages, areas |
| Media | Profile photos and cover images, with the staff check |
| Safety | Blocks, reports, staff actions, the banned word list, and the shared rule for who may see whom |
| Connections | Requests and connections |
| Notifications | Notification list, settings and the outbox |
| Chat | Conversations, members, messages, live delivery |
| Discovery | Home, search, feature switches, saved items, My Discovery |
| Now | Sessions and invitations |
| Activities | Activities and members |
| Events | Events, registrations and organizer updates |
| Communities | Communities, members, roles, posts and replies |
| Places | Places, the OpenStreetMap import and team corrections |
| Opportunities | Listings, their categories and skills, and applications |

**One visibility rule.** One database function owned by Safety, for example `wecan.can_discover(viewer, target)`, answers whether both people are eligible, the target is visible (the viewer may be hidden, C13), and neither blocked the other. A second, `wecan.may_interact(viewer, target)`, leaves out the People visibility, for shared plans and groups. Other roles may execute them without reading blocks, birth dates or account rows. This follows the existing `user_has_password` function. Lists apply them inside the query, before ranking and paging, so page sizes never hint at hidden records. Their query plans are checked against representative data.

**Links between features.** An activity stores the identifier of its place or community. The owning feature answers "may this person use it?" and "may this viewer see it?". The page of a place asks [Activities and Events](PLACES.md#plans-at-a-place) for its plans with their own lists, so Places never reads their tables.

**Database roles.** Each feature gets its own least-privilege role. Module 1 already uses many connections, so pool sizes are [planned for all roles together](../registration/SHARED_LIMITS.md#database-connections).

## 3. Access

| Scope | Allows |
| --- | --- |
| `discovery:use` | Own Discovery profile, all seven features, saved items, notifications, blocks and reports |
| `chat:use` | Reading and sending messages, and the live connection |

Every operation has its own named policy. The acting person always comes from the token, never from the request. Staff routes use separate staff accounts and sign-in, never an app token (C21).

## 4. Proposed API

Paths are relative to `/api/v1`. Errors are Problem Details with stable codes, as in [ERRORS.md](../../ERRORS.md). A shared prefix is written once.

| Feature | Routes |
| --- | --- |
| Profile | `GET` and `PUT /discovery/profile` · `PUT /discovery/profile/visibility` · `GET /discovery/interests`, `/languages`, `/areas?query=` |
| Images | `GET` and `POST /discovery/profile/photos` · `DELETE /discovery/profile/photos/{photoId}` · `PUT /discovery/profile/photos/order` · `PUT` and `DELETE /events/{eventId}/cover` · `PUT` and `DELETE /communities/{communityId}/cover` |
| Safety | `GET /blocks` · `PUT` and `DELETE /blocks/{userId}` · `POST /reports` |
| [People](PEOPLE.md#operations) | `GET /people` · `GET /people/{userId}` · [`GET /people/cards` · `PUT`, `DELETE /people/{userId}/choice`](SWIPING.md) |
| Connections | `POST` and `GET /connections/requests` · `POST /connections/requests/{requestId}/accept`, `/decline`, `/cancel` · `GET /connections` · `DELETE /connections/{connectionId}` |
| Notifications | `GET /notifications` · `PUT /notifications/{notificationId}/read` · `PUT /notifications/read` · `GET` and `PUT /notifications/settings` · `PUT` and `DELETE /notifications/devices/{installationId}` |
| Chat | `GET /conversations` · `GET /conversations/{conversationId}` · `PUT /conversations/{conversationId}/read` · `PUT /conversations/{conversationId}/mute` · `DELETE /conversations/{conversationId}/messages/{messageId}` · `GET` and `POST /conversations/{conversationId}/messages` · `POST /conversations/{conversationId}/leave` · live connection at `/live` |
| [NOW](NOW.md#operations) | `GET` and `POST /now/sessions` · `GET /now/sessions/{sessionId}` · `GET /now/me` · `POST /now/sessions/{sessionId}/pause`, `/resume` (also after a match), `/extend`, `/end`, `/invitations` · `GET /now/invitations` and `/now/invitations/{invitationId}` · `POST /now/invitations/{invitationId}/accept`, `/decline`, `/cancel` |
| [Activities](ACTIVITIES.md#operations) | `GET` and `POST /activities` · `GET` and `PUT /activities/{activityId}` · `POST /activities/{activityId}/publish`, `/cancel`, `/join`, `/leave`, `/invitations` · `GET /activities/{activityId}/members` · `POST /activities/{activityId}/members/{userId}/accept`, `/decline`, `/remove` |
| [Events](EVENTS.md#operations) | `GET` and `POST /events` · `GET` and `PUT /events/{eventId}` · `POST /events/{eventId}/publish`, `/cancel` · `GET` and `POST /events/{eventId}/updates` · `PUT` and `DELETE /events/{eventId}/registration` · `GET /events/{eventId}/registrations` · `DELETE /events/{eventId}/registrations/{userId}` |
| [Communities](COMMUNITIES.md#operations) | `GET` and `POST /communities` · `GET` and `PUT /communities/{communityId}` · `POST /communities/{communityId}/publish`, `/join`, `/leave`, `/transfer`, `/close`, `/invitations` · `GET /communities/{communityId}/members` · `POST /communities/{communityId}/members/{userId}/accept`, `/decline`, `/remove` · `PUT /communities/{communityId}/members/{userId}/role` · `GET` and `POST /communities/{communityId}/posts` · `PUT /communities/{communityId}/read` · `GET` and `DELETE /communities/posts/{postId}` · `GET` and `POST /communities/posts/{postId}/replies` · `DELETE /communities/replies/{replyId}` |
| [Places](PLACES.md#operations) | `GET /places` · `GET /places/categories` · `GET /places/{placeId}`. Its plans are `GET /activities?place=` and `GET /events?place=`. |
| [Opportunities](OPPORTUNITIES.md#operations) | `GET` and `POST /opportunities` · `GET /opportunities/categories`, `/skills` · `GET` and `PUT /opportunities/{opportunityId}` · `POST /opportunities/{opportunityId}/publish`, `/close` · `GET` and `POST /opportunities/{opportunityId}/applications` · `POST /opportunities/{opportunityId}/applications/{applicationId}/accept`, `/decline`, `/withdraw` |
| [Shared](DISCOVERY_HOME.md#operations) | `GET /discovery/home` · [`GET /discovery/search`](SEARCH.md) · `GET /discovery/features` · `GET /discovery/mine` · `GET /discovery/plan-allowance` · `GET /saved` · `PUT` and `DELETE /saved/{type}/{id}` |
| Staff | [Sign-in and the team](STAFF_ACCOUNTS.md#operations), [waiting list, reports, accounts and banned words](REPORT_REVIEW.md#operations), [photos](PHOTOS.md#operations), [new communities, first events, listings and communities without an owner](COMMUNITIES.md#the-check-by-staff). [Place entries](PLACES.md#the-work-of-the-team). |

**Lists.** The answer is `{"items": [], "nextCursor": null}`. The page size is 20 by default *(suggested)* and 50 at most *(guide)*. The cursor is opaque and the order has a tiebreaker.

**Safe answers.** Each response is built for its viewer: a stranger, a member and the owner of one event get different fields. For example, `onlineLink` exists only in a registered person's answer, and a hidden meeting place only in an accepted member's.

| Status | Example codes |
| --- | --- |
| 400 | `invalid_input`, `invalid_bio` and the like for one field, `contact_details_not_allowed`, `text_not_allowed` |
| 403 | `discovery_not_available`, `role_required` |
| 404 | `not_found` for missing, hidden and blocked alike, and for a feature that is switched off |
| 409 | `profile_incomplete`, `consent_outdated`, `profile_hidden`, `request_already_waiting`, `request_closed`, `now_already_active`, `now_ended`, `now_not_longer`, `activity_full`, `event_full`, `already_started`, `registration_closed`, `owner_must_transfer`, `listing_closed`, `deadline_passed`, `already_applied`, `application_closed` |
| 429 | `rate_limited`, with Retry-After |
| 503 | `service_unavailable`, `consent_unavailable` |

`role_required` is used only for people who may already see the record. Everyone else gets 404.

## 5. Proposed tables

New tables follow the [agreed conventions](../registration/REGISTRATION_REQUIREMENTS.md#10-database-conventions--agreed): plural snake_case, UUID v7 keys, `timestamptz`, and `smallint` statuses with fixed values. Migration numbers are given out when each step is built.

| Feature | Table | Main rules in the database |
| --- | --- | --- |
| Profiles | `areas` | Parent area, country code, English and Nepali names, centre |
| Profiles | `interests`, `languages`, `activity_categories` | Unique code, labels, active flag |
| Profiles | `discovery_profiles` | One per user, area, bio, show-age flag, `visible_since` (empty means hidden) |
| Profiles | `user_interests`, `user_intents`, `user_languages` | Unique per user and value |
| Media | `media_files` | Owner, purpose, random storage key, size, type, check state. A profile photo has a position from 1 to 4, unique per person (C35). A cover names its event or community instead. |
| Safety | `banned_words` | Unique word and language, active flag. Changed by staff only. |
| Safety | `blocks` | Unique pair, no blocking oneself |
| Safety | `reports` | Target type and id, responsible person, reason, note, copied text, state. One open report per person and target. |
| Safety | `staff_actions` | Actor, target, action, reason, time. Rows cannot be changed. |
| Connections | `connections` | The two user ids in a fixed order. A partial unique index allows one pending or accepted row per pair. Declined rows are kept, because they decide whether a sender may ask again (C12). |
| Notifications | `notifications`, `notification_settings` | Index on recipient and time. One row of settings per user, with a switch for each group of alerts. |
| Notifications | `push_devices` | One row per user and app installation, with its Firebase ID, which belongs to one account at a time. Removed when the push service no longer knows it. |
| Notifications | `phone_alerts` | One row per notification and phone until it is sent |
| Notifications | `outbox_events` | Index on unprocessed events |
| Chat | `conversations` | Private or activity group. One private chat per pair (C10), with the two user ids in a fixed order. One group chat per activity. |
| Chat | `conversation_links` | Why a private chat is allowed: connection, NOW invitation or application, with its start and end |
| Chat | `conversation_members`, `messages` | Unique member. Unique conversation, sender and client message id. |
| Discovery | `saved_items` | Unique user, type and id. Checked again on every read. |
| Now | `now_sessions` | Audience is people nearby or connections (C14). A partial unique index allows one open session per user. Length at most 2 hours. |
| Now | `now_invitations` | Unique session and sender. A partial unique index allows one accepted invitation per session at a time (C15). |
| Activities | `activities` | Capacity, end after start, optional place and community, who sees the place (C16) |
| Activities | `activity_members` | Unique activity and user, role, status |
| Events | `events` | Status includes waiting for review (C17), capacity above zero, end after start, deadline not after the start, optional place and community |
| Events | `event_registrations` | Unique event and user, status |
| Events | `event_updates` | Organizer's text, time |
| Communities | `communities` | At most one owner, scope, visibility, joining rule, status, including waiting for review (C18) and read-only with its closing date (C26) |
| Communities | `community_members` | Unique community and user, role, status |
| Communities | `community_posts`, `community_replies` | Author, text, moderation state |
| [Places](PLACES.md#data) | `places`, `place_source_entries`, `place_corrections`, `place_covers` | Source, optional outside id (unique per source), last checked time, status. Team corrections and the cover with its origin and credit are kept apart. |
| [Opportunities](OPPORTUNITIES.md#data) | `opportunities`, `opportunity_skills`, `opportunity_categories`, `skills` | Work arrangement, closing time, status, including waiting for review (C20) |
| [Opportunities](OPPORTUNITIES.md#data) | `opportunity_applications` | Unique listing and applicant, introduction, status |

The birth date stays in `user_profiles`. Discovery stores no copy and no calculated age. No table holds a person's coordinates.

**Lifecycle changes** are named operations, such as publish or cancel. A normal edit never changes a status.

```text
Activity, event     draft → published → completed
                                      ↘ cancelled
Event (first one)   draft → waiting for review → published, or back to draft
Community           draft → waiting for review → active → closed
                                                 active ⇄ read-only → closed
NOW session         active ⇄ paused or matched → ended or expired
Connection          pending → accepted → removed
                            ↘ declined, cancelled, expired
Community member    pending → accepted → left, removed
                            ↘ declined
Listing             draft → waiting for review → published → closed or expired
Application         pending → accepted, declined, withdrawn
```

Staff can remove any published record. Its owner sees it as removed, and others get 404.

## 6. Rules that need care

**Races.** The database decides, not the app:

- A request, a block and an acceptance for one pair take the same lock, so a block can never lose against an acceptance.
- Seats in activities and events are taken by locking the parent row, counting, then writing.
- Starting NOW closes the person's ended session and opens the new one in one transaction. The unique index is the last defence.
- Ownership transfer changes both roles in one transaction, so a community never has two owners. It has none only while it is read-only after its owner's account ended (C26).
- Repeated registrations and applications return the first result.

**Expiry.** Every read and action compares times with the database clock. Background jobs only tidy up and send notices.

**Outbox.** An action and its event are saved in one transaction. A background service then creates the notification and the live update. Repeating an event is safe, because each event is for one person and creates at most one notification. A cancelled event with many registrations is handled in batches.

**Live updates.** SignalR only tells the app what to read again. PostgreSQL holds the truth, and the app reads what it missed after a reconnect. See [decision 0005](../../decisions/0005-live-updates.md).

- Permission is checked on connecting, before every signal, and on every read and send.
- Signing out a device, suspending an account, blocking someone or leaving a chat stops delivery at once.
- Several servers need nothing more, because the signals travel through PostgreSQL.

**Search.** Each feature searches its own records with PostgreSQL text search, in English and Nepali. The shared [search](SEARCH.md) asks each feature for its first few results and never copies private records into one index.

**Ranking.** Fixed, explainable weights kept in configuration. No machine learning, and no score in any answer.

**Distance.** Each area stores the coordinates of its centre as plain numbers. The server works out the rounded distance between two areas, which needs no PostGIS and no position of a person (C30). The centre itself is not sent to the app.

**[Places source](PLACES.md#the-refresh).** A background job imports OpenStreetMap places for all of Nepal (C29) and refreshes them on a schedule (C19). Requests from the app read only WeCan's own tables. Imported values and the team's corrections are stored apart, so a refresh never overwrites a correction, and the licence of each part stays clear. The import sits behind an interface, so another source can be added later. [Decision 0008](../../decisions/0008-openstreetmap-places.md) covers the licence and how the data is downloaded.

**[Images](PHOTOS.md).** The server checks the real type and size, re-encodes the image, removes location data, stores it under a random name and shows it only after staff approve it (C7). Until then only its owner and staff can open it. Staff can remove it later after a report. Storage is Cloudflare R2 (C34), see [decision 0007](../../decisions/0007-photo-storage.md). It sits behind an interface. The check does too: each photo has one check state and a record of who or what decided it, so an automatic check with staff as backup can replace the staff check later without changing the app or the API (C7).

**Text filter.** One Safety contract checks each public text before it is saved, after making letter case, spacing and Unicode forms the same (C23). It runs inside WeCan, matches whole words, and never logs the text. Chat does not call it.

**Consent.** Becoming visible is recorded in the consent history with a new document type, `discovery`. Hiding is recorded as a withdrawal.

**Deletion.** Each step that adds personal data also extends the existing deletion job, its grants and its tests in the same pull request. A request to delete or deactivate an account cancels that person's coming activities and events in the same transaction, through database triggers (C25), and Communities passes ownership on or makes the community read-only (C26). Until that runs, a host who is not active already blocks joining. When the deletion completes, the job erases the text and author of that person's posts, replies and messages. The empty row stays, so order, replies and unread counts keep working (C27). Copies held in a report are kept apart, for staff only.

**Logs.** Bios, messages, posts, applications, report text and search words never appear in logs. The live connection's token is kept out of logged addresses.

**Starting limits, per person (C33, the last two *(suggested)*):** 20 connection requests, 20 NOW invitations, 20 applications, 10 reports, 5 new activities, 3 new events, 3 new listings and 1 new community a day, 60 messages a minute, and 300 [profile views](PEOPLE.md#operations) an hour.

## 7. Build order

All seven features must be finished before public launch (C2). The order below is only for building. Unfinished features stay switched off. Steps are named D1 to D16, because "1A" already means a registration step here and something else in the guide. Large steps may be split into several pull requests, each with its page, tests, OpenAPI change and Postman folder.

### Phases

The steps are grouped into six phases, as in Module 1 (owner, 2026-12-24). Phases are built in order, and each step is planned briefly, built and reviewed before the next. All six are finished before launch.

| Phase | Delivers | Steps |
| --- | --- | --- |
| 1 Foundation | Discovery profile, block and report, feature switches and saved items | D1, D2, D5 |
| 2 Contact | Connection requests, notifications and chat | D3, D4 |
| 3 Staff and photos | Staff sign-in and checks, then photos | D10, D6 |
| 4 Meeting people | People, WE CAN NOW and Activities | D7, D8, D9 |
| 5 Groups, places and opportunities | Communities, Events, Places and Opportunities | D11, D12, D13, D14 |
| 6 Finish and launch | Home, search, My Discovery, phone notifications and launch checks | D15, D16 |

### Steps

| Step | Delivers | Guide's ticket | Needs steps | Needs topics |
| --- | --- | --- | --- | --- |
| D1 | [Discovery profile](DISCOVERY_PROFILE.md), onboarding, area and choice lists. Skills and categories come with the first feature that uses them. | F0-02 | — | T1, T2, T3 |
| D2 | [Block and report](SAFETY.md), the banned word filter and the shared visibility rules | F0-03 | D1 | T14 |
| D3 | [Connections, notifications and the outbox](CONNECTIONS.md) | F0-04 | D2 | T4, T13 |
| D4 | [Text chat with live updates](CHAT.md) | F0-04 | D3, decision record for SignalR | T4, T14 |
| D5 | [Feature switches and saved items](SHARED_PARTS.md) | F0-05 | D2 | — |
| D6 | [Photos](PHOTOS.md) with the staff photo check (C7). [Cover images](PHOTOS.md#covers) joined with D12. Built early, because setup requires an approved photo (C6). | F0-02 | D1, D10, a storage service | T16 |
| D7 | [People](PEOPLE.md) | 1A-01 | D3 to D6 | T5 |
| D8 | [WE CAN NOW](NOW.md) | 1A-02 | D7 | T6 |
| D9 | [Activities with group chat](ACTIVITIES.md) | 1A-03 | D4 to D6 | T7 |
| D10 | [Staff accounts and sign-in](STAFF_ACCOUNTS.md) (part 1), then [report review](REPORT_REVIEW.md) (part 2): one waiting list, content and account actions and the banned words, with two roles: staff, and manager for bans (C37) | F0-03 | D2 | T12 |
| D11 | [Communities](COMMUNITIES.md), with community activities | 1B-01 | D9, D10 | T9 |
| D12 | [Events](EVENTS.md), with community events, and [cover images](PHOTOS.md#covers) | 1B-02 | D10, D11 | T8 |
| D13 | [Places](PLACES.md), linked to activities and events | 1B-03 | D9, D10, D12, licence decision record | T10 |
| D14 | [Opportunities](OPPORTUNITIES.md) | 1C-01 | D4, D6, D10 | T11 |
| D15 | [Home and My Discovery](DISCOVERY_HOME.md) across all seven, shared [search](SEARCH.md), and [phone alerts](PHONE_ALERTS.md) with their settings (C24) | 1A-04, 1B-04 | D7 to D14 | T1 |
| D16 | [Launch checks](LAUNCH_CHECKS.md): load, privacy, deletion, security review, all switches on | 1C-02 | D15, the finished admin dashboard | T15 |

**What could run side by side, if time gets short:** D5 and D10 after D2. D6 after D10, next to D3 and D4. D14 after D4 and D10.

**Critical path:** D1 → D2 → D3 → D4 → D9 → D11 → D12 → D15 → D16.

D10 is the first part of the [admin dashboard](../../ROADMAP.md#admin-dashboard-and-5e-deferred-built-last), which is a separate website. The owner wants the whole dashboard ready before launch (C21). Its statistics and other parts can be built any time before D16.

## 8. Testing

Each operation has a success test and a denial test against real PostgreSQL. The [acceptance scenarios](DISCOVERY_REQUIREMENTS.md#16-acceptance-scenarios) become tests in the step that delivers them. In addition:

- one shared set of visibility tests runs against every list, detail, search and link route: hidden, blocked in both directions, suspended, deactivated, pending deletion, deleted, and without a birth date;
- a second set checks that private communities and member-only plans never leak through places, home, search, saved items or notifications;
- races run with parallel requests: last seats, two NOW starts, two crossing requests, a block against an acceptance, and two ownership transfers;
- expiry is tested one second before and after each limit, with the cleanup job stopped;
- the database roles are checked to have no more access than listed;
- the OpenStreetMap import is tested with sample files, including broken and changed entries;
- load tests aim for the guide's target, 95% of normal requests under 500 ms, under an agreed load. [The results](LAUNCH_CHECKS.md#speed) are recorded.

## 9. Review before coding

1. Done: the topics in [section 18 of the requirements](DISCOVERY_REQUIREMENTS.md#18-decisions-to-make) are decided.
2. Done: these pages hold each confirmed answer.
3. Done: the owner approved the requirements and this design on 2026-12-24.
4. D1 gets its own short plan before any code.
