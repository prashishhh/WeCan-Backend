# Discovery D9 — activities with a group chat

Step D9 lets a person plan something for a small group, find the plans of others and talk with the group. It follows section 7 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C5, C16, C23, C25, C27 and C33.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowseActivities | `GET /api/v1/activities?category=&area=&from=&to=&community=&cursor=&limit=` | 200 `{"items": [card], "nextCursor"}`, the soonest first |
| CreateActivity | `POST /api/v1/activities` | 201 `{"activityId"}`, a draft. The same `clientActivityId` again gives the first one back. |
| GetActivity | `GET /api/v1/activities/{activityId}` | 200 `{"card", "description", "costNote", "hasMeetingPlace", "meetingPlace", "placeId", "placeShownTo", "conversationId", "saved", "waiting"}` |
| UpdateActivity | `PUT /api/v1/activities/{activityId}` | 204 |
| PublishActivity | `POST /api/v1/activities/{activityId}/publish` | 204 |
| CancelActivity | `POST /api/v1/activities/{activityId}/cancel` | 204 |
| JoinActivity | `POST /api/v1/activities/{activityId}/join` | 200 `{"status"}`: `accepted` or `pending` |
| LeaveActivity | `POST /api/v1/activities/{activityId}/leave` | 204 |
| InviteToActivity | `POST /api/v1/activities/{activityId}/invitations` `{"userId"}` | 204 |
| ListActivityMembers | `GET /api/v1/activities/{activityId}/members?status=` | 200 `{"items": [{"person", "status", "since"}], "nextCursor"}` |
| AcceptActivityMember | `POST /api/v1/activities/{activityId}/members/{userId}/accept` | 204 |
| DeclineActivityMember | `POST /api/v1/activities/{activityId}/members/{userId}/decline` | 204 |
| RemoveActivityMember | `POST /api/v1/activities/{activityId}/members/{userId}/remove` | 204 |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. While Activities is [switched off](SHARED_PARTS.md#feature-switches), every route answers 404. Lists have [pages](SAFETY.md#lists-in-pages).

## What a host enters

| Field | Rule |
| --- | --- |
| `title` | Up to 80 characters on one line |
| `description` | Up to 1,000 characters |
| `category` | A code from `GET /api/v1/discovery/categories` |
| `areaCode` | A city or municipality |
| `startsAt`, `endsAt` | The start is in the future, at most 90 days ahead (C33). The end is after it, at most 7 days later (C39). |
| `timeZone` | A name from the IANA list, such as `Asia/Kathmandu` |
| `capacity` | 2 to 50, with the host (C33) |
| `joining` | `open`, or `approval` when the host answers each person |
| `visibility` | `public`, `invite_only`, or `community` for the members of one community |
| `communityId` | Optional, a [community](#activities-of-a-community) of the host. Required for `community`, refused for `invite_only`. |
| `meetingPlace` | Optional, up to 200 characters. The app asks for a public place, never a private home. |
| `placeId` | Optional, a [place](PLACES.md#plans-at-a-place) from the list, in the area of the activity. Without a `meetingPlace`, its name and address are used. |
| `placeShownTo` | `members`, which is the default, or `everyone` (C16) |
| `costNote` | Optional, up to 140 characters. Information only: the app takes no money. |
| `clientActivityId` | Only for creating: a random identifier from the app, the same for every attempt to save one draft |

- A wrong value answers 400 `invalid_input` with `field`. `time` stands for the start, the end and the time zone together.
- Strangers read these texts. They refuse phone numbers, email addresses and links with `contact_details_not_allowed`, as a safety default for the owner to confirm, and [banned words](SAFETY.md#banned-words) with `text_not_allowed`. Both name the `field`.
- A change sends every field again. It is possible until the start.

## States

```text
draft → published → completed     its end has passed
draft or published → cancelled    by its host, with the host's account, or by staff
```

- Only the host sees a draft. It can be written before staff approved a photo; publishing needs the finished setup with an approved photo (409 `profile_incomplete` with `missing`).
- "Full" is `going` equal to `capacity`. "In progress" is the time between start and end. Neither is stored.
- A person creates 5 activities in 24 hours (C33). The next one answers 429 `rate_limited` with `Retry-After`.
- Repeating an action gives the same answer. Creating does so with `clientActivityId`: an attempt without an answer can be sent again, and neither makes a second draft nor uses up the limit (C52, tested with several at once). A repeated one saves nothing, also when its text differs.
- `GET /discovery/plan-allowance` says [how many are left](DISCOVERY_HOME.md#what-a-person-can-still-plan) before somebody fills in the form.

## Who sees an activity

| Person | Sees |
| --- | --- |
| The host | Everything, always |
| An accepted member | Everything, also when it is over or cancelled |
| A person who asked or was invited | The activity until it ends, without a hidden meeting place |
| Everyone else | A public activity until it ends, without a hidden meeting place |

- An activity for a community exists only for its members, the host and the people in it.
- The list shows public activities that have not started. A full one stays in it.
- Looking around needs no finished setup (C5).
- When the meeting place is hidden, `hasMeetingPlace` is true and `meetingPlace` and `placeId` are null, so the app can say that members see it.
- Everyone sees how many are going. Only the group sees who.
- The host and members are named by their display name. The username and the photo are there only while the person [appears in People](PEOPLE.md) for the reader, so a hidden person stays hidden.
- After a block, neither person finds the other's activities. Two people who are already in the same one keep the plan they share.
- Everything a person may not see answers 404 `not_found`.

## Joining

```text
(none) → accepted                open joining, or an invitation
(none) → pending → accepted      the host accepts
pending → declined               the host refuses
accepted → removed               the host removes
pending, accepted, invited → withdrawn     by the person
```

- Joining needs a finished setup with an approved photo. The person may be hidden in People.
- A seat is taken by locking the activity, counting and writing. Several people who take the last seat at the same moment give one member, and 409 `activity_full` for the others (tested).
- A pending request holds no seat.
- Nobody joins or is accepted after the start: 409 `already_started`.
- A person who was declined or removed cannot ask again, unless the host invites them. Asking and taking it back works 3 times for each activity. Both answer 409 `request_closed`.
- `canJoin` on every card says beforehand whether joining would give a seat or a new request (C52). It is false for the host and members, for a request that waits, when the activity is full or has started, and for a person who cannot ask again. The setup of the person is not part of it. A test holds it against the answers of joining.
- `waiting` tells the host how many people wait, on the activity as in [My Discovery](DISCOVERY_HOME.md#my-discovery). It is null for everyone else, for a draft and when it is over.
- The host invites their [connections](CONNECTIONS.md), once each (409 `already_invited`). An invited person is accepted at once, also when the host approves others. Members cannot invite (C33).
- A person leaves at any time before the end, without a reason, also after a block. The host cannot leave (409 `host_cannot_leave`) and cancels instead.
- Capacity cannot go below the number of people in the group: 409 `capacity_below_members`.
- A block and a join at the same moment: the block wins (tested).

## Activities of a community

- A member of an active [community](COMMUNITIES.md) puts an activity on its page with `communityId`. With `visibility` `public` everyone finds it, also in the general list. With `community` only members do, and only on that page.
- `GET /api/v1/activities?community=` is that page. It is empty for a person who may not see the community.
- The card names the community only to people who may see it. An activity never tells anyone that an invite-only community exists.
- The activity is on the page while its host is a member. When the host leaves or is removed, it goes on for the people in it and a public one stays in the general list, both without the community's name.
- A draft of a host who left cannot be published for that community: 409 `not_in_community`. The host takes the community out of it first.
- A person who leaves the community keeps a seat they have. The host can remove them.

## The group chat

Publishing opens one chat for the activity, with the operations of [CHAT.md](CHAT.md). Its `kind` is `activity`, `person` is null and `activity` holds the identifier and title.

- The host and accepted members are in it. A new member can read what was written before.
- Whoever leaves or is removed loses the whole chat in the same transaction.
- It accepts messages until 7 days after the end (C33), or after a cancellation. It stays readable after that.
- While it is open, a member leaves the activity and not the chat: 409 `leave_activity_first`. A closed chat can be left.
- Two members with a block between them do not read each other's messages, and hear nothing of them. Everyone else reads both. Neither is told why.

## Notifications

| `type` | Told | Taken back when |
| --- | --- | --- |
| `activity_requested` | The host, once while anybody waits | Nobody waits any more |
| `activity_accepted` | The person | — |
| `activity_declined` | The person who was refused or removed, without a reason | — |
| `activity_invited` | The invited person | It is answered or taken back |
| `activity_place_hidden` | The host, when staff [hide the place](PLACES.md#plans-at-a-place) of a coming activity | — |
| `activity_changed` | Every member, when the area, the place or the time changes. `changes` names `time`, `place` or both (C52). | The activity is cancelled |
| `activity_reminder` | The host and every member, 24 hours before the start, or 2 hours before when it was published later than that | The activity is cancelled |
| `activity_cancelled` | Every member | — |

`subjectId` is always the activity. A second `activity_changed` replaces the first. While that one was unread, its `changes` stay in the new one, so nobody misses the new time because the place changed after it. A background service looks every minute for plans to remind of and to complete. Several servers may run it, and each plan is handled once. Every read and action compares the time itself, so a late service changes nothing else.

## Accounts that close

When an account is deactivated, suspended, banned or about to be deleted, a database trigger cancels its coming activities at once and tells every member (C25). It also gives back the person's seats in the activities of others. Nothing of this returns with the account.

## Reports and saved items

- The [report](SAFETY.md#reports) target `activity` is for everyone but the host. It copies the host's public profile with the title, description, meeting place and note about costs. "Hide content" by [staff](REPORT_REVIEW.md) cancels the activity and shows it to nobody, its host included.
- An activity can be [saved](SHARED_PARTS.md#saved-items). The list shows its title, category, area, start and host while the person may see it.

## Data

Migration `032_activities.sql` adds the tables below, functions and a trigger, and widens conversations, notifications and reports. An older API version keeps working beside it, but does not know group chats, so all servers are updated together. Migration `034_community_posts.sql` adds `community_id`. Migration `058_plans_page.sql` adds the identifier from the app and what changed to the notifications.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Activity: texts, area, times, group size, choices | The plan itself | See [above](#who-sees-an-activity) | The host's account is deleted. A cancelled draft goes after 30 days. |
| Member: state and times | Seats, requests and invitations | The host, and the group for accepted members | The account of either is deleted. Requests and invitations that gave no seat go 30 days after the activity closed. |

When a host's account is deleted for good, the group chat stays for the others without a title (C27). Logs never contain a text, a place or a person.

The new role `wecan_activities` in [tools/sql/activities-role.sql](../../../tools/sql/activities-role.sql), connected through ConnectionStrings__WeCanActivities, reaches no birth date, full name, contact, block, message or report. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts it.

## For later steps

| Part | Use |
| --- | --- |
| `PlanTime` | Start, end, time zone and reminder of any plan |
| `IPlanTimes` | A feature whose plans the background service reminds of and completes |
| `Outcome` and `Refusal`, with `RefusalProblems` in the API | One answer for each reason to refuse, the same in every feature |
| `FeatureGate` | Signed in, and the feature is switched on |
| `PublicTextCheck` | Contact details and banned words in public texts |

Step D11 adds the visibility "members of one community", and step D15 the notifications on the phone and the list of a person's own activities.

## App review

- Every activity, person and message can be reported, and every person blocked (Apple guideline 1.2).
- The app takes no money for an activity and says so beside the note about costs (guideline 3.1).
- The area is chosen from a list, so no location permission is needed (guideline 5.1).

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 032, creates the role and adds ConnectionStrings__WeCanActivities to `.env` without changing other values. Switch Activities on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). A host and a guest, each with an approved [photo](PHOTOS.md#local-testing), are needed for a group. Then use the Postman folder "21. Activities".
