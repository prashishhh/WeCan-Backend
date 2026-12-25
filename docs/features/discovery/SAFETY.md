# Discovery D2 — block, report and the banned word filter

Step D2 adds the safety rules that every Discovery feature builds on: people can block each other and report to WeCan's staff, public texts are checked for banned words, and one shared rule in the database decides who may see and contact whom. It follows section 14 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C22, C23 and C27.

Staff read and answer reports as described in [report review](REPORT_REVIEW.md) (step D10).

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BlockUser | `PUT /api/v1/blocks/{userId}` | 204 |
| UnblockUser | `DELETE /api/v1/blocks/{userId}` | 204, always |
| ListBlocks | `GET /api/v1/blocks?cursor=&limit=` | 200 `{"items": [{"userId", "displayName", "username", "blockedAt"}], "nextCursor"}` |
| ReportContent | `POST /api/v1/reports` `{"targetType", "targetId", "reason", "note"}` | 202 `{"reportId"}` |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it). They share its limit of 120 requests a minute.

## Blocking

- A block works at once and in both directions, whoever made it. The other person is not told, and no answer hints at it.
- Blocking twice, or unblocking someone who was never blocked, changes nothing and gives the same answer.
- Unblocking removes only the caller's own block. It restores nothing that the block ended.
- An unknown or deleted account gives 404 `not_found`. The caller's own account gives 400 `invalid_input`.
- The list shows only the caller's own blocks. A person who was suspended or left stays on it unchanged, so the list does not tell what happened to an account.

A block also ends the connection, closes the [chat](CHAT.md) and cancels any waiting request between the two people, in the same transaction, see [CONNECTIONS.md](CONNECTIONS.md#blocking).

## The shared rules

Every later feature asks these database functions inside its own queries, before sorting and paging, so a page size never hints at a hidden person:

| Function | Yes when | Used by |
| --- | --- | --- |
| `wecan.may_interact(viewer, target)` | Both accounts may use Discovery, and neither blocked the other | Shared plans, groups and chats |
| `wecan.can_discover(viewer, target)` | The same, and the target chose to appear. The viewer may be hidden (C13). | People and NOW |

They answer only yes or no. A role that may call them cannot read a block, a birth date or an account status. `wecan.lock_pair(one, other)` makes a block, a request and an acceptance between the same two people take turns, so none of them can slip past a block.

## Reports

| Member | Rule | Refused with |
| --- | --- | --- |
| `targetType` | `profile`, or `connection_request` for its [introduction](CONNECTIONS.md#reporting-an-introduction). `message` for a [chat message](CHAT.md#reporting-a-message). `photo` for [one photo](PHOTOS.md#reports) of a profile. `now_session` and `now_invitation` for [WE CAN NOW](NOW.md#reports). `activity` for an [activity](ACTIVITIES.md#reports-and-saved-items). `community` for a [community](COMMUNITIES.md#reports-and-saved-items), `community_post` and `community_reply` for what is written in it. `event` for an [event](EVENTS.md#reports-and-saved-items). `place` for a [place](PLACES.md#reports-and-saved-items). `opportunity` for a [listing](OPPORTUNITIES.md#reports-and-saved-items) and `opportunity_application` for an [application](OPPORTUNITIES.md#reports-and-saved-items) to one. Each feature adds its own type. | 400 `invalid_target` |
| `targetId` | The person's user identifier, not the caller's own, or the identifier of the record | 400 `invalid_target`, 404 `not_found` |
| `reason` | `harassment`, `impersonation`, `scam`, `unsafe_activity`, `objectionable_content`, `under_age`, `self_harm`, `child_abuse`, `threat`. A place takes only `incorrect_place_data`, `scam`, `unsafe_activity` and `objectionable_content`, and `incorrect_place_data` fits nothing else. | 400 `invalid_reason` |
| `note` | Optional, up to 500 characters. Not checked for banned words, because it may quote what was said. | 400 `invalid_note` |

- **The copy.** A report keeps the display name, username and bio as they were at that moment. A later edit or deletion does not change it (C27).
- **No escape.** Hiding, blocking the reporting person, deactivation or a suspension does not prevent a report, and the answer is the same in each case.
- **One open report for each reason.** Reporting the same thing again for the same reason while the first report is open returns that report. Another reason adds a report to the same case, so somebody who learns more can say so. After staff close the case, a new report can be sent.
- **Urgent reports.** `harassment`, `unsafe_activity`, `under_age`, `self_harm`, `child_abuse` and `threat` come first for the team, see [urgent reports](REPORT_REVIEW.md#urgent-reports). WeCan is no emergency service: before the last three are sent, the app shows whom to call.
- **Limit.** Ten ordinary reports in any 24 hours (C33), and 30 urgent ones counted apart, so a used-up limit never keeps somebody in danger from asking for help. Then 429 `rate_limited` with `Retry-After`. It is counted in the database, so it also holds across servers and for requests sent at once (tested).
- The reported person never learns who reported them.

## Banned words

The filter checks each public text before it is saved (C23). A refused text returns 400 `text_not_allowed`, and nothing is saved. It covers the bio, and [usernames and display names](../users/NAME_CHANGES.md#names-that-are-not-allowed) at sign-up and at each change. Later features pass their own texts to the same contract, `IPublicTextFilter`. Chats are never checked.

- Only whole words and phrases match, so a harmless word that contains a banned one is allowed.
- Capitals, accents, extra spaces, joiners, full-width letters, common Nepali spelling variants and words spelled out letter by letter make no difference.
- It does not understand meaning, and a deliberate misspelling passes until staff add it. Reports and staff are the second line of defence.
- The list is read from the database and kept in memory for one minute. When it cannot be read, nothing is saved.
- The answer does not say which word was refused, and the text is never logged.

Migration `023_banned_words.sql` holds a first list in English and Nepali for the owner to review. Staff [edit it](REPORT_REVIEW.md#banned-words).

## Lists in pages

This step adds the paging that every later list uses. `limit` is 20 by default and 50 at most. `nextCursor` is opaque, and null on the last page. A made-up cursor returns 400 `invalid_input`. A cursor from someone else's list shows nothing of that list, because every query still applies the caller's own rules (tested).

## Data

Migration `022_safety.sql` adds `blocks`, `reports`, `banned_words` and the functions above. It only adds, so an older API version keeps working beside it.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Block: the two accounts and the time | Keeping two people apart | The person who blocked | Unblocked, or the deletion of either account completes |
| Report: both accounts, reason, note, copied text | Letting staff judge what happened | [Staff only](REPORT_REVIEW.md) | The note and the copy are deleted 12 months after the case is closed (C33) |

A report outlives both accounts. After a completed deletion, its references lead to an emptied account row, and only the copied text and the note remain.

## Database role

The new role `wecan_safety` in [tools/sql/safety-role.sql](../../../tools/sql/safety-role.sql), connected through ConnectionStrings__WeCanSafety, which the API requires while the token server is on. It changes blocks, adds reports and reads the banned words. It can never read a report's note or copy, close or delete a report, or read a contact or a birth date. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this, and that no other role reaches these tables.

## App review

Apple's [guideline 1.2](https://developer.apple.com/app-store/review/guidelines/) asks four things of an app with user content:

| Asked for | Here |
| --- | --- |
| A method for filtering objectionable material from being posted | The banned word filter, and the [staff check of every photo](PHOTOS.md#the-check-by-staff) |
| A way to report offensive content, with timely responses | `POST /api/v1/reports`, handled within the [targets of the team](REPORT_REVIEW.md#urgent-reports) (C22, C43) through the [waiting list](REPORT_REVIEW.md#the-waiting-list) |
| The ability to block abusive users | `PUT /api/v1/blocks/{userId}` |
| Published contact information | The app shows WeCan's support address. The owner provides it before launch. |

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migrations 022 and 023, creates the role and adds ConnectionStrings__WeCanSafety to `.env` without changing other values. The Postman collection's folder "12. Block and report" needs a second account: set the variable `otherUserId` to its identifier, which `GET /api/v1/users/me` returns for that account.

## Later

- The feature steps end invitations and applications in the block's transaction.
- To be decided by the owner: whether display names and usernames are checked for banned words too. C23 names bios, posts and listings.
