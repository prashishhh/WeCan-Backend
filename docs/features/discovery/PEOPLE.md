# Discovery D7 — People

Step D7 lets a person find others from all of Nepal and open their profile. From there they send a [connection request](CONNECTIONS.md#sending-a-request). It follows section 5 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C5, C13, C30, C33 and C38.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowsePeople | `GET /api/v1/people?intent=&interest=&area=&minAge=&maxAge=&language=&cursor=&limit=` | 200 `{"items": [card], "nextCursor"}` |
| GetPerson | `GET /api/v1/people/{userId}` | 200 `{"person": card, "bio", "interests", "languages", "photos", "request"}` |
| FindPersonByUsername | `GET /api/v1/people/by-username?username=` | As GetPerson |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. One account opens up to 100 profiles (C39) and reads up to 60 pages of the list an hour, counted across all servers, so nobody copies everybody; guesses count too, and after that the answer is 429 `rate_limited` with `Retry-After`. While People is [switched off](SHARED_PARTS.md#feature-switches), all answer 404.

A **card** holds `userId`, `displayName`, `username`, `age`, `area`, `sameArea`, `distanceKm`, `intents`, `sharedInterests`, `photo` and `contact`.

- `age` is null unless the person shows it. The birth date, full name, email and phone number are never part of an answer.
- `photo` is the [main photo](PHOTOS.md#the-life-of-a-photo), with links that work for one hour.
- `contact` is `{"state", "id"}`: `none`, `request_sent`, `request_received` or `connected`, seen from the caller. The app offers a request, an answer or the chat. People who are connected stay in the list with this state.
- `request` is there while `contact.state` is `request_received`: `{"introduction", "expiresAt"}` of the [request](CONNECTIONS.md#sending-a-request) this person sent to the caller (C54). `contact.id` is the one to accept or decline. It is null in every other state, so the sender and others read nothing of it. The role of People still cannot read an introduction; the one of connections does.
- Each entry of `photos` has an `id`, so that a single photo can be [reported](SAFETY.md#reports).

## Who is listed

Somebody appears only when all of this is true:

1. They chose to appear, and their account may use Discovery.
2. Neither of the two blocked the other.
3. They look for at least one of the wanted things.
4. They fit every other filter.

The caller may be hidden (C13), but has to finish the setup first (C5): both routes answer 409 `profile_incomplete` with `missing` until there are intents, interests, an area and a bio. A photo that still waits for staff is no obstacle to looking around.

| Filter | Finds |
| --- | --- |
| `intent`, repeatable | People with at least one of them. Without it, the caller's own intents count. |
| `interest`, up to 10 | People with at least one of them |
| `area` | People in this one city or municipality |
| `minAge`, `maxAge`, 18 to 120 | **Only people who show their age**, so no filter can tell a hidden one |
| `language`, up to 5 | People who speak at least one of them |

A wrong value answers 400 `invalid_input`. An empty list never says why it is empty, or how many people live somewhere. The app offers a wider area or other interests.

## The order

Best fitting first, with the weights of the client's guide:

| Part | Weight | Full when |
| --- | --- | --- |
| Shared interests | 35% | The person has all of the caller's interests |
| Wanted intents | 30% | The person has all of the wanted intents |
| Area | 20% | Both chose the same area. It counts half at 50 km. |
| Freshness | 15% | The profile changed today. It counts half after 30 days. |

- The halfway points of area and freshness are technical defaults in `PeopleRules`.
- People who fit equally well take turns from day to day, so the same ones are not always on top.
- **The score is never sent**, and the cursor does not hold it. A number beside a person would read as a judgement of them.

## Distance

The distance is measured between the centres of the two chosen areas, in a straight line, and rounded to tens of kilometres with at least 10. In the same area, `sameArea` is true and there is no number: the app shows "In your city". GPS is never used, and no centre leaves the database. Nobody can work out from it where a person lives or is.

## Pages

The cursor holds how many people came before, and nothing about anybody. When the list changes between two pages, a person can repeat or be skipped, and the app shows each `userId` once. A list ends after 1,000 people, a technical limit that also stops anyone from copying everybody. Filters reach the rest.

## Finding somebody by their username

Whoever knows a whole username opens that profile directly (decision C44).

- **Only the exact name.** Capitals do not matter. A part of a name, a display name, an email address and a phone number find nobody, and there is no list of suggestions. The app leaves out the `@`.
- **Goals and interests are not compared,** because whoever types a whole username knows whom they look for.
- **Everything that protects the other person counts:** they chose to appear, neither blocked the other, and both accounts may use Discovery. The caller finished their setup. The database function `person_by_username` applies the rule itself, so the API never learns of a name it may not show.
- **One answer.** A hidden, blocked, suspended or unknown person, and the caller's own name, give the same 404 `not_found`.
- **Guessing is limited.** Every attempt counts towards the 100 profiles an hour, together with GetPerson.
- The username is sent as a query value, which the log of the API leaves out. A proxy in front of it must not log query strings either.

A username that was given up finds nobody. Whether it can be found is decided with the profile: there is no second setting.

## Closed doors

Opening a profile checks everything again, so a card from an old list opens nothing that is hidden now. A person who does not exist, is hidden, suspended, or blocked either way gives the same 404 `not_found`. So does the caller's own account: their own profile is at `GET /discovery/profile`.

## Speed

The rank is worked out from plain columns. The visibility rule is then asked person by person in that order, until the page is full. The answer is the same as asking it for everybody first, and it needs a fraction of the time.

Measured on a small development machine with 100,000 visible people in PostgreSQL 16:

| Question | Time |
| --- | --- |
| The first page from all of Nepal | 0.5 seconds |
| The last page before the end at 1,000 | 0.7 to 0.8 seconds |
| One city and an age range | 0.2 seconds |

When far more people than that appear, the next step is to keep each person's answers in one row for the list. The app would not notice.

## Photos in other lists

The lists of [requests and connections](CONNECTIONS.md#operations) and the [chats](CHAT.md#operations) now show the other person's main photo as `person.photo`. A closed chat, for example after a block, keeps the name and shows no photo.

## Data

Migration `030_people.sql` adds two views and two functions, and no table. It only adds, so an older API version keeps working beside it.

| Part | What it is for |
| --- | --- |
| `wecan.visible_people` | What a stranger may read of those who chose to appear, with the age only when it is shown |
| `wecan.shown_photos` | Approved photos |
| `wecan.area_distances(area)` | Distances without the centres |
| `wecan.profile_setup(account)` | Which parts of the setup are done, for every feature that needs it, such as [WE CAN NOW](NOW.md) |

Nothing is stored about who looked at whom, so there is nothing to delete with an account. What somebody decides about a [card](SWIPING.md#data) is stored for a time. Logs never contain a filter or a person.

The new role `wecan_people` in [tools/sql/people-role.sql](../../../tools/sql/people-role.sql), connected through ConnectionStrings__WeCanPeople, only reads. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts that it reaches no birth date, full name, contact, block or introduction.

## App review

- People are never told an exact place, and choosing an area needs no location permission (Apple guideline 5.1).
- Everyone in the list chose to appear, accepted the Discovery document and is 18 or over by their recorded birth date.
- A profile and each photo can be reported, and its person blocked, from the profile page (guideline 1.2).

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 030, creates the role and adds ConnectionStrings__WeCanPeople to `.env` without changing other values. Switch People on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches), and set up a second person with an approved [photo](PHOTOS.md#local-testing) and a visible profile. Then use the Postman folder "19. People".

## Not built

- One card at a time is a feature of its own: [swiping](SWIPING.md).
- The shared [search](SEARCH.md) does not find people, so nobody can be looked up by name. The owner still has to confirm this.
