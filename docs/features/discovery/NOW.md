# Discovery D8 — WE CAN NOW

Step D8 lets a person say "I am free right now" for up to two hours, and lets others ask to meet. It follows section 6 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C5, C11, C14, C15, C23, C33 and C51.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowseNowSessions | `GET /api/v1/now/sessions?cursor=&limit=` | 200 `{"items": [{"sessionId", "person", "contact", "details", "invited"}], "nextCursor"}` |
| GetNowSession | `GET /api/v1/now/sessions/{sessionId}` | 200, one item of that list |
| StartNowSession | `POST /api/v1/now/sessions` | 201 `{"sessionId", "endsAt"}` |
| GetOwnNow | `GET /api/v1/now/me` | 200 `{"session", "lastChoices", "invitationsLeft"}` |
| PauseNowSession | `POST /api/v1/now/sessions/{sessionId}/pause` | 204 |
| ResumeNowSession | `POST /api/v1/now/sessions/{sessionId}/resume` | 204 |
| ExtendNowSession | `POST /api/v1/now/sessions/{sessionId}/extend` `{"minutes"}` | 200 `{"endsAt"}` |
| EndNowSession | `POST /api/v1/now/sessions/{sessionId}/end` | 204 |
| SendNowInvitation | `POST /api/v1/now/sessions/{sessionId}/invitations` `{"note"}` | 201 `{"invitationId"}` |
| ListNowInvitations | `GET /api/v1/now/invitations?direction=received\|sent` | 200 `{"items": [...], "nextCursor"}` |
| GetNowInvitation | `GET /api/v1/now/invitations/{invitationId}` | 200, one item of that list |
| AcceptNowInvitation | `POST /api/v1/now/invitations/{invitationId}/accept` | 200 `{"conversationId"}` |
| DeclineNowInvitation | `POST /api/v1/now/invitations/{invitationId}/decline` | 204 |
| CancelNowInvitation | `POST /api/v1/now/invitations/{invitationId}/cancel` | 204 |
| ListActivityCategories | `GET /api/v1/discovery/categories` | 200 `{"items": [{"code", "name", "nameNe"}]}` |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. While WE CAN NOW is [switched off](SHARED_PARTS.md#feature-switches), every `/now` route answers 404. Lists have [pages](SAFETY.md#lists-in-pages).

## Starting a session

| Field | Rule | Refused with |
| --- | --- | --- |
| `minutes` | 30, 60, 90 or 120, starting now | 400 `invalid_input` with `field` |
| `intents` | At least one, each once | The same |
| `audience` | `nearby` or `connections` | The same |
| `category` | Optional, from the list of categories | The same |
| `areaCode` | Optional. Without it, the area of the profile counts. | The same |
| `note` | Optional, up to 140 characters | The same for a wrong text, `contact_details_not_allowed`, or `text_not_allowed` |

- The publisher needs a finished setup with an approved photo (409 `profile_incomplete` with `missing`) and a visible profile (409 `profile_hidden`).
- A person has one open session, whichever phone starts it. Another start answers 409 `now_already_active` with `sessionId`. Two starts at the same moment make one session (tested).
- Strangers read the note, so it refuses phone numbers, email addresses and links, as a [bio](DISCOVERY_PROFILE.md) does. This is a safety default for the owner to confirm. The note of an invitation is read by one person and is only checked for banned words.
- `lastChoices` in `GET /now/me` is what the newest session said, so the app can fill in the form.

- `invitationsLeft` in the same answer is how many of the 20 invitations in 24 hours the person can still send.

The 15 categories are a first list for the owner to review. Activities (step D9) use the same one.

## Who sees a session

| Audience | Who |
| --- | --- |
| `nearby` | People whose own area is the area of the session and who look for at least one of its intents (C14) |
| `connections` | The publisher's [connections](CONNECTIONS.md), wherever they are |

In both cases `wecan.can_discover` decides as well: the publisher appears to others, both accounts may use Discovery, and neither blocked the other. The visitor may be hidden, but has to finish the setup first. A photo that waits for staff is no obstacle to looking.

- A session names a city or municipality. **No position, distance or place is asked for, stored or shown.**
- `contact` is `{"state", "id"}`, as in [People](PEOPLE.md): `none`, `request_sent`, `request_received` or `connected`. Sessions, invitations and `match` in `GET /now/me` have it, so the app offers "Connect" without opening the profile, which counts towards the limit of 100 an hour.
- `GET /now/sessions/{sessionId}` opens exactly what the list shows. The caller's own session is in `GET /now/me`.
- A session that is not meant for a person answers 404 `not_found`, as one that does not exist. This holds for a connections-only session opened by its identifier.

## States of a session

```text
active ⇄ paused
active → matched → active     an invitation was accepted; its publisher shows the session again
matched → paused              the person whose invitation was accepted cannot come after all
any of them → ended           by its publisher, by hiding the profile, or with the account
any of them → expired         its time is over
```

- Only an active session is listed and can be invited to.
- A pause does not move the end time. Waiting invitations stay, and accepting one answers 409 `now_paused`.
- A pause and an acceptance at the same moment: one of them wins, never both (tested).
- `extend` gives an open session more time (C51), also while it is paused or matched. `minutes` is the **whole length from its start**: 60, 90 or 120. The app offers the lengths above `details.minutes`. Two hours stay the limit, so somebody who is free for longer starts again. Asking twice, as after a lost connection, adds nothing twice. A shorter length answers 409 `now_not_longer`.
- More time keeps the waiting invitations, moves the end of the chats it opened, and takes back a `now_ending` that was already told, so the publisher hears of the new end.
- Nothing happens after the end time. Every read and action compares the time itself, so a late background job changes nothing: 409 `now_ended`.
- Repeating an action gives the same answer.
- Database triggers end a session when its publisher hides the profile, or the account is deactivated, suspended, banned or leaving. No way of doing that can forget it.

## Invitations

1. The visitor invites: finished setup with an approved photo, visible profile, one invitation for each session, and 20 in 24 hours (C33). A repeated one answers 409 `already_invited`, also after it was cancelled or declined.
2. The publisher accepts one at a time (C15). This hides the session and opens the [chat](CHAT.md) of the two people in the same transaction. **It does not connect them.**
3. The other waiting invitations cannot be accepted meanwhile: 409 `now_matched`. When the plan falls through, the publisher resumes the session. The accepted invitation becomes `released`, its sender is told, and the others can be accepted again.
4. The sender of an accepted invitation can cancel it as well, when they cannot come after all (C51). The publisher is told, and the session becomes **paused**: it does not appear again before its publisher wants that. The one invitation for this session is used up.

- Two acceptances at the same moment: one wins (tested).
- Each invitation has `details`, what the session says, so its sender still knows what the meeting is about. `direction` is `received` or `sent`.
- A cancellation and a new start at the same moment end the plan once, and one person is told (tested).
- A decline is silent. The invitation leaves the sender's list, and nothing tells them why.
- Only the publisher accepts or declines, and only the sender cancels. Everyone else gets 404 `not_found`.
- Waiting invitations expire with the session.

## The chat

A chat that a session opened accepts messages until 24 hours after the session ends (C11). When the publisher ends it early, the 24 hours count from then. When the two people connect in that time, the same chat stays open. Old messages stay readable. A plan that falls through does not close it, so the two can still say why. `closesAt` of the [chat](CHAT.md) is null once they are connected.

## Blocking

A block cancels the invitations between the two people and closes the chat in its own transaction. A session that was matched with the other person becomes **paused**: it does not show itself again until its publisher wants that. Nobody is told about it, and more time for the session never opens that chat again (tested).

## Notifications

| `type` | Told | `subjectId` | Taken back when |
| --- | --- | --- | --- |
| `now_invitation_received` | The publisher | The invitation | It is answered or cancelled, or the session closes |
| `now_invitation_accepted` | The sender | The invitation | The plan falls through |
| `now_plan_cancelled` | The other one of the two, when the publisher shows the session again or the sender cancels after the acceptance | The invitation | — |
| `now_ending` | The publisher, 10 minutes before the end | The session | The session closes or gets more time |

`now_plan_cancelled` reaches the phone in quiet hours too, as `now_invitation_accepted` does: somebody may be on the way. The publisher who ends a matched session tells nobody, because the two may have met already.

A background service looks every minute for sessions to close and publishers to tell. Several servers may run it, and each session is handled once.

## Changes while the app is open

The [live connection](CHAT.md#the-live-connection) says `{"kind": "now", "id": null}` when the person's own session or an invitation of theirs changed. The app then reads `GET /now/me` and the invitations it shows again. Database triggers send it, so no way of changing them can forget it.

- It never says what changed. A decline is not signalled to the sender.
- **The list of other people's sessions has no signal.** Telling every phone in a city about every start and end would cost much and tell more than the list does. The app reads the list when it opens, when it is pulled down, and about once a minute while it is on the screen. It removes a card by itself at `endsAt`.

## Reports

The [report](SAFETY.md#reports) target `now_session` is for anyone else, and `now_invitation` for the publisher who received it. Both copy the sender's public profile and the note. "Hide content" by [staff](REPORT_REVIEW.md) removes the note.

## Data

Migration `055_now_plans.sql` adds the longer sessions, the signals and `now_plan_cancelled`. No new personal data is stored. Migration `031_now.sql` adds the tables below, functions and two triggers, and widens the kinds of notifications and reports. An older API version keeps working beside it.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Session: intents, category, note, area, audience, times | Saying that a person is free | Its audience, while it is active | 30 days after it closed, or the deletion of the account completes |
| Invitation: both accounts, note, state, times | Asking to meet | The two people | With its session, or the deletion of either account completes |
| `activity_categories` | A list without personal data | Everybody in Discovery | — |

The 30 days let a person report a session after the meeting. Logs never contain a note, an area or a person.

The new role `wecan_now` in [tools/sql/now-role.sql](../../../tools/sql/now-role.sql), connected through ConnectionStrings__WeCanNow, reaches no birth date, full name, contact, block, message or report. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts it.

## App review

- The app needs no location permission: the area is chosen from a list (Apple guideline 5.1).
- Nobody appears without choosing to, both by the profile switch and by starting a session.
- A session, an invitation and a person can be reported, and the person blocked (guideline 1.2).
- Both people have a photo that staff approved, and strangers cannot write to each other before one accepts.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies the migrations, creates the role and adds ConnectionStrings__WeCanNow to `.env` without changing other values. Switch WE CAN NOW on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). Two people in the same area, each with an approved [photo](PHOTOS.md#local-testing) and a visible profile, are needed for an invitation. Then use the Postman folder "20. WE CAN NOW".

## Later

- "Make this an activity" fills in the form of Activities (step D9) in the app. Nothing is shared before the person confirms, and the server needs nothing for it.
- "Did it go well?" after a meeting is a page of the app with the [report](#reports) next to it. No answer is stored.
- Step D15 sends the notifications to the phone.
