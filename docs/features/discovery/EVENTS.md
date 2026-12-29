# Discovery D12 — events with registration

Step D12 lets a person organize a free gathering for a wider audience. People register and get a seat, and the organizer writes them updates. It follows section 8 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C5, C17, C23, C25, C27 and C33. Cover images come with the second part of this step.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowseEvents | `GET /api/v1/events?category=&area=&from=&to=&community=&cursor=&limit=` | 200 `{"items": [card], "nextCursor"}`, the soonest first |
| CreateEvent | `POST /api/v1/events` | 201 `{"eventId"}`, a draft |
| GetEvent | `GET /api/v1/events/{eventId}` | 200 `{"card", "description", "venue", "placeId", "onlineLink", "refusal", "newCover", "saved"}` |
| UpdateEvent | `PUT /api/v1/events/{eventId}` | 204 |
| SetEventCover | `PUT /api/v1/events/{eventId}/cover`, a form with `file` | 204, the picture [waits for staff](PHOTOS.md#covers) |
| RemoveEventCover | `DELETE /api/v1/events/{eventId}/cover` | 204 |
| PublishEvent | `POST /api/v1/events/{eventId}/publish` | 200 `{"status"}`: `published` or `waiting_for_check` |
| CancelEvent | `POST /api/v1/events/{eventId}/cancel` | 204 |
| RegisterForEvent | `PUT /api/v1/events/{eventId}/registration` | 204 |
| UnregisterFromEvent | `DELETE /api/v1/events/{eventId}/registration` | 204 |
| ListEventRegistrations | `GET /api/v1/events/{eventId}/registrations?cursor=&limit=` | 200 `{"items": [{"userId", "displayName", "registeredAt"}], "nextCursor"}`, the newest first |
| RemoveEventRegistration | `DELETE /api/v1/events/{eventId}/registrations/{userId}` | 204 |
| ListEventUpdates | `GET /api/v1/events/{eventId}/updates?cursor=&limit=` | 200 `{"items": [{"updateId", "text", "sentAt"}], "nextCursor"}`, the newest first |
| SendEventUpdate | `POST /api/v1/events/{eventId}/updates` `{"clientUpdateId", "text"}` | 201 `{"updateId"}` |

The card holds `cover` with the links to the approved [cover](PHOTOS.md#covers), or null. `newCover` is one that waits or was refused, with `state`, `refusal` and `links`, for the organizer only.

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. While Events is [switched off](SHARED_PARTS.md#feature-switches), every route answers 404. Lists have [pages](SAFETY.md#lists-in-pages).

## What an organizer enters

| Field | Rule |
| --- | --- |
| `title` | Up to 80 characters on one line |
| `description` | Up to 2,000 characters |
| `category` | A code from `GET /api/v1/discovery/categories` |
| `areaCode` | A city or municipality |
| `startsAt`, `endsAt` | The start is in the future, at most 180 days ahead (C39). The end is after it, at most 14 days later. |
| `timeZone` | A name from the IANA list, such as `Asia/Kathmandu` |
| `venue` | Up to 200 characters, for everyone to see. The app asks for a public place, never a private home. |
| `placeId` | Optional, a [place](PLACES.md#plans-at-a-place) from the list, in the area of the event. Without a `venue`, its name and address are used. |
| `onlineLink` | An `https` address of a named site, up to 500 characters, without a user name or password in it. Only the organizer and registered people read it. |
| `capacity` | 1 to 1,000. The organizer takes no seat. |
| `registrationEndsAt` | Optional, not after the start. Without it, registration ends at the start. |
| `visibility` | `public`, or `community` for the members of one community |
| `communityId` | Optional, a [community](#events-of-a-community) of the organizer. Required for `community`. |
| `clientEventId` | Only for creating: a random identifier from the app, the same for every attempt to save one draft |

- An event needs a `venue`, an `onlineLink` or both. There is no price: every event is free.
- A wrong value answers 400 `invalid_input` with `field`. `time` stands for the start, the end and the time zone together.
- Strangers read the title, the description and the venue. They refuse phone numbers, email addresses and links with `contact_details_not_allowed`, as a safety default for the owner to confirm, and [banned words](SAFETY.md#banned-words) with `text_not_allowed`. Both name the `field`.
- A change sends every field again. It is possible until the start.

## States

```text
draft → published → completed                 its end has passed
draft → waiting_for_check → published         staff approve it
waiting_for_check → draft                     staff refuse it, or its start passes first
draft, waiting or published → cancelled       by its organizer, with their account, or by staff
```

- Only the organizer and staff see an event before it is published. It can be written before staff approved a photo; publishing needs the finished setup with an approved photo (409 `profile_incomplete` with `missing`).
- "Full" is `registered` equal to `capacity`. "In progress" is the time between start and end. Neither is stored.
- A person creates 3 events in 24 hours (C33). The next one answers 429 `rate_limited` with `Retry-After`.
- Repeating an action gives the same answer. Creating does so with `clientEventId`, as for [activities](ACTIVITIES.md#states) (C52).

## The check of a first event

Staff check the first event of an organizer before others see it (C17), and so every next one until one is approved. After staff removed an event of an organizer, the next one is checked again.

- `needsCheck` in `GET /discovery/plan-allowance` says beforehand whether the next event will be checked (C52), so the app can warn while the organizer still chooses the time. Publishing asks the same rule, the function `checks_events_of`.
- The database function `publish_event` decides whether a check is needed. The API has no way to publish around it.
- The event is in the [waiting list](REPORT_REVIEW.md#the-waiting-list) of staff as `content_check` with `targetType` `event`. They read, approve or refuse it with the [operations for communities](COMMUNITIES.md#the-check-by-staff). Their answer has the times, the venue, the link and the capacity as well.
- While staff look at it, nothing in it can change (409 `waiting_for_check`), so they decide about exactly what will be shown. The organizer can still cancel it.
- A refused event carries what staff wrote in `refusal`, for its organizer only. It can be changed and sent again.
- An event whose start passes while it waits never goes public. It is a draft again, and its organizer is told. The app warns when a first event starts in less than 24 hours.
- A [change of a published event](CONTENT_CHANGES.md) applies at once for the time, the seats and the way the venue is written. A new text, link or venue waits for staff, while others see the approved version.

## Who sees what

| Person | Sees |
| --- | --- |
| The organizer | Everything, always |
| A registered person | Everything but the names of the others, also when it is over or cancelled |
| Everyone else | A public event until it ends, without the link and the updates |

- `isOnline` tells everyone that there is a link. `onlineLink` is null for people without a seat.
- The list shows public events that have not started. A full one stays in it.
- Looking around needs no finished setup (C5).
- Everyone sees how many registered. Only the organizer sees who, by display name and nothing else. Registering never adds a person to People.
- The organizer is named by the display name. The username and the photo are there only while the person [appears in People](PEOPLE.md) for the reader.
- After a block, neither person finds the other's events. A person who already has a seat keeps it and can give it back.
- An event for a community exists only for its members, the organizer and registered people.
- Everything a person may not see answers 404 `not_found`.

## Registering

```text
(none) → registered → given back → registered
registered → removed          by the organizer
```

- Registering needs a finished setup with an approved photo. The person may be hidden in People.
- A seat is taken by locking the event, counting and writing. Several people who take the last seat at the same moment give one registration, and 409 `event_full` for the others (tested). There is no waiting list.
- Repeating a registration takes no second seat.
- After `registrationEndsAt` nobody registers: 409 `registration_closed`. The organizer of an event cannot register for it (409 `own_event`).
- A person gives the seat back at any time before the end, without a reason, also after a block.
- The organizer can remove a person, who then cannot register again. They get the same 409 `registration_closed`, without a reason.
- `canRegister` on every card says beforehand whether registering would give a seat (C52). It is false for the organizer and registered people, when the event is full or registration has ended, and for a person who was removed. The setup of the person is not part of it.
- Capacity cannot go below the number of registered people: 409 `capacity_below_registered`.

## Updates

- The organizer writes to everyone registered at once. Nobody can answer, and there is no group chat.
- An update has up to 1,000 characters. [Banned words](SAFETY.md#banned-words) are refused. Links and phone numbers are allowed, because only registered people read it.
- The app gives each update a random identifier. Sending again with the same one saves nothing new, returns the first one and tells nobody twice.
- 5 updates for each event in 24 hours. The next one answers 429 `rate_limited` with `Retry-After`.
- Updates are possible from the moment the event is public until 7 days after its end or cancellation (409 `event_closed`). They cannot be changed or deleted.
- A person who registers later reads the earlier ones too.

## Events of a community

- A member of an active [community](COMMUNITIES.md) puts an event on its page with `communityId`. With `visibility` `public` everyone finds it, also in the general list. With `community` only members do, and only on that page.
- `GET /api/v1/events?community=` is that page. It is empty for a person who may not see the community.
- The card names the community only to people who may see it.
- The event is on the page while its organizer is a member. After that it goes on for registered people, and a public one stays in the general list, both without the community's name.
- A draft of an organizer who left cannot be published for that community: 409 `not_in_community`.

## Notifications

| `type` | Told | Taken back when |
| --- | --- | --- |
| `event_approved`, `event_refused` | The organizer | — |
| `event_cover_approved`, `event_cover_refused` | The organizer | — |
| `event_change_approved`, `event_change_refused`, `event_change_expired` | The organizer, about a [change](CONTENT_CHANGES.md) | — |
| `event_check_expired` | The organizer, when the start passed before staff decided | — |
| `event_registered` | The person, as a confirmation | They give the seat back, or the event is cancelled |
| `event_registration_removed` | The person, without a reason | — |
| `event_place_hidden` | The organizer, when staff [hide the place](PLACES.md#plans-at-a-place) of a coming event | — |
| `event_changed` | Everyone registered, when the time changes, and when staff approve [another change](CONTENT_CHANGES.md#notifications). `changes` names `time`, `place`, `link` and `details`, which stands for the title, description and category (C52). | The event is cancelled |
| `event_updated` | Everyone registered, about the newest update only | They give the seat back |
| `event_reminder` | The organizer and everyone registered, 24 hours before the start, or 2 hours before when it was published later than that | The event is cancelled |
| `event_cancelled` | Everyone registered | — |

`subjectId` is always the event. A second `event_changed` replaces the first and keeps the `changes` of an unread one, as for [activities](ACTIVITIES.md#notifications). The background service that reminds of [activities](ACTIVITIES.md#notifications) looks every minute for events to remind of, to complete and to give back unchecked. Several servers may run it, and each event is handled once. Every read and action compares the time itself, so a late service changes nothing else.

## Accounts that close

When an account is deactivated, suspended, banned or about to be deleted, a database trigger cancels its coming events at once and tells everyone registered (C25). It also gives back the person's seats in the events of others. Nothing of this returns with the account.

## Reports and saved items

- The [report](SAFETY.md#reports) target `event` is for everyone but the organizer. It copies the organizer's public profile with the title, description, venue, link, last 10 updates and cover. "Hide content" by [staff](REPORT_REVIEW.md) cancels the event and shows it to nobody, its organizer included.
- An event can be [saved](SHARED_PARTS.md#saved-items). The list shows its title, category, area, start and cover while the person may see it.

## Data

Migration `035_events.sql` adds the tables below, functions and a trigger, and widens notifications, reports and the check by staff. Migration `036_covers.sql` adds [covers](PHOTOS.md#covers). They change no existing data, and an older API version keeps working beside them.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Event: texts, area, venue, link, times, capacity, choices | The gathering itself | See [above](#who-sees-what) | The organizer's account is deleted. A cancelled draft goes after 30 days. |
| Registration: state and times | Seats | The person, and the organizer for those with a seat | The account of either is deleted. One that was given back or removed goes 30 days after the event closed. |
| Update: text and time | Telling registered people | The organizer and registered people | The event is deleted |
| Check: a copy of what was sent, the decision | Judging a first event | Staff | 12 months after the decision, or until the organizer's account is deleted |

Logs never contain a text, a link or a person.

The new role `wecan_events` in [tools/sql/events-role.sql](../../../tools/sql/events-role.sql), connected through ConnectionStrings__WeCanEvents, cannot change the state of an event, and reaches no birth date, full name, contact, connection, block, message, report or check. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts it.

## For later steps

| Part | Use |
| --- | --- |
| `PlanFilter` and `PlanSql` | One filter and one check of category, area and community, shared with Activities |
| `OnlineLink` | An https address that is safe to show |

Step D15 adds the notifications on the phone and the list of a person's own events. A "verified" badge for organizers is not part of the launch, because there is no way yet to verify one.

## App review

- Every event and person can be reported, and every person blocked. Staff check a first event before others see it and act on reports within 24 hours (Apple guideline 1.2).
- Events are free, and the app takes no money for them (guideline 3.1).
- The app opens the link outside, after showing its address, and never signs in there for the person.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migrations 035 and 036, creates the role and adds ConnectionStrings__WeCanEvents to `.env` without changing other values. Switch Events on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). An organizer and a guest, each with an approved [photo](PHOTOS.md#local-testing), and a [staff account](STAFF_ACCOUNTS.md#local-testing) are needed. Then use the Postman folder "23. Events".
