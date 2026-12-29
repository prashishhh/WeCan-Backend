# Discovery D15, part 2 — the first screen and My Discovery

Two reads bring the seven features together. The first screen shows the start of every list. My Discovery shows what the person takes part in. Neither has data of its own: each feature answers for its own records and applies its own access rules.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| GetDiscoveryHome | `GET /api/v1/discovery/home?area=` | 200 with the first screen |
| ListOwnItems | `GET /api/v1/discovery/mine?type=&when=&needsAnswer=&cursor=&limit=` | 200 with one page of one type |
| GetPlanAllowance | `GET /api/v1/discovery/plan-allowance` | 200 `{"activities": {"left", "nextAt"}, "events": {"left", "nextAt", "needsCheck"}, "opportunities": {"left", "nextAt"}}` |

All need the scope `discovery:use`, an account that [may use Discovery](DISCOVERY_PROFILE.md#who-may-use-it), and share the limit of 120 requests a minute. A value that is not understood gives 400 `invalid_input`.

## The first screen

| Field | Holds |
| --- | --- |
| `area` | The saved city or municipality, or null |
| `missing` | What the [profile](DISCOVERY_PROFILE.md) still needs before the person can take part. Empty when nothing is missing. |
| `unread` | Unread notifications. 100 means 100 or more. |
| `nowSession` | The person's own open [WE CAN NOW](NOW.md) session, or null |
| `people` | Who fits best, from all of Nepal (C29) |
| `activities`, `events`, `places` | Those in the area |
| `communities`, `opportunities` | Those in the area, and those that have no area, such as a global community or remote work |

- **Up to 6 cards** in each list. They are the ones the feature's own list starts with, with the same fields. "See all" opens that list.
- **`area` in the address** looks at another city or municipality and leaves the saved one alone. Without a saved area and without this value, the lists show all of Nepal.
- **Null or empty.** A list is null while its feature is switched off. It is empty when nothing fits. The app then offers to look further away, as nothing widens by itself.
- **Before the setup.** Somebody new sees everything that is public. `people` is null until they filled in their own profile, and `missing` says what to ask for. A photo that waits for staff is still in `missing`, and `people` already opens.

The parts are read at the same time, each on the database role of its feature. If one of them fails, the whole answer does, so that the app never takes a failure for an empty list.

## My Discovery

`type` is one of five, and `when` is `current` (the default) or `past`.

| `type` | `current` | `past` | `mine` |
| --- | --- | --- | --- |
| `activity` | Drafts, coming and running ones, requests that wait, invitations | Completed or cancelled ones they hosted or had a seat in | `host`, `accepted`, `pending`, `invited` |
| `event` | Drafts, those with staff, coming and running ones | Completed or cancelled ones they organized or registered for | `organizer`, `registered` |
| `community` | Every one that is not closed, requests that wait, invitations | Closed ones | `owner`, `admin`, `moderator`, `member`, `pending`, `invited` |
| `opportunity` | Drafts, those with staff, published ones | Closed or expired ones | `publisher` |
| `application` | Those that wait for an answer | Answered or withdrawn ones | `applicant` |

- **Order.** Current activities and events start with the soonest, and every other list with the newest.
- **`status`** uses the codes of the feature. The time counts at once: a plan whose end has passed is `completed` before the background job marks it.
- **`waiting`** is how many people wait for the person's answer. Only the host, the publisher, and the owner and admins of a community get it.
- **`needsAnswer=true`** lists only what waits for the person: an invitation to them, and an item whose `waiting` is above 0 (C52). It has pages and an order of its own, so the app can show all of it on top of the list.
- **`going` and `capacity`** of an activity or event are the numbers of its card. **`conversationId`** opens the group chat of an activity, for its host and members once it is published, and the chat with the publisher for an accepted application (C57). They are null for every other type (C52).
- **`id`** opens the record in its feature. An application has its own `id`, and `opportunityId` while its listing can still be opened. Its title is the one the person saw when applying.
- **`host`** of an activity and **`organizer`** of an event are the same person object as on the card: `userId`, `displayName`, `username` and `photo`. The same rules hold. Somebody who does not appear in People for the caller, such as after a block, keeps the display name of the shared plan, and `username` and `photo` are null. A photo that staff did not approve is never sent. Both are null for every other type.
- **`members` and `newPosts`** of a community are the numbers of its card. `newPosts` is null for somebody who asked to join or is invited. Both are null for every other type (C56).
- **`publisher`** of an application is the person object of the listing's card, so the app can say whose it is. It and `conversationId` are null after a block, and once that account closed. **`category`** of an opportunity is the one on its card. Both are null for every other type (C57).
- **`cover`** of an event or community is the approved cover as `small`, `large` and `expiresAt`, as on the card, or null without one. A new cover that waits or was refused is not sent, not even to the organizer or owner, who finds it in GetEvent or GetCommunity. It is null for every other type.
- **What is left out.** Plans that were declined, left or removed from, drafts that were given up, and what staff removed. A block takes a waiting request away. It takes no seat away, as in the feature itself.

Connection requests and NOW invitations have their own lists: [`GET /connections/requests`](CONNECTIONS.md) and [`GET /now/invitations`](NOW.md).

## What a person can still plan

| Field | Holds |
| --- | --- |
| `left` | How many new ones the person can create now, up to 5 activities, 3 events and 3 opportunities. Each one counts for 24 hours, also a draft and a cancelled or closed one. |
| `nextAt` | When the next one is possible, while `left` is 0. Otherwise null. |
| `needsCheck` | Whether staff look at the [first event](EVENTS.md#the-check-of-a-first-event) before others see it |

`activities`, `events` or `opportunities` is null while its feature is switched off. With all three switched off the answer is 404. The numbers promise nothing: creating and publishing ask again under a lock.

## How it is built

- `DiscoveryCardsReader` asks the same interfaces as the lists of the features, also for the [search](SEARCH.md), so the first screen cannot show what a list hides.
- `IOwnItems` is implemented once for each type, in the folder of the feature that owns it. `OwnItemSql` adds the paging and the check of the account around each query, and the person and the cover from the same parts as the cards.
- Opening the first screen uses up to nine database connections for a moment, one from each [pool](../registration/SHARED_LIMITS.md).
- The first screen and My Discovery need no migration, no role and no setting of their own. Nothing is logged about what a person sees.

## Local testing

The Postman folder "27. First screen and My Discovery" reads both. Switch the features on first, as described in [SHARED_PARTS.md](SHARED_PARTS.md).

## To be confirmed by the owner

- 6 cards in each list.
- An answered application moves to `past` at once, also an accepted one. Its chat is in the list of chats.
