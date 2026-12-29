# Discovery D14 — opportunities

Step D14 lets a person look for others to work or learn with. It follows section 11 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C5, C13, C20, C23, C25 and C33. A person publishes a listing, staff check it, others [apply](#applications), and an accepted application opens a private [chat](CHAT.md).

Opportunities are not a job board. Paid work, lending, fundraising, investments and promises of income have no place in it.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowseOpportunities | `GET /api/v1/opportunities?category=&skill=&workArrangement=&area=&community=&cursor=&limit=` | 200 `{"items": [card], "nextCursor"}`, the newest first |
| ListOpportunityCategories | `GET /api/v1/opportunities/categories` | 200 `{"items": [{"code", "name", "nameNe"}]}` |
| ListSkills | `GET /api/v1/opportunities/skills` | 200, the same form |
| CreateOpportunity | `POST /api/v1/opportunities` | 201 `{"opportunityId"}`, a draft. The same `clientOpportunityId` again gives the first one back. |
| GetOpportunity | `GET /api/v1/opportunities/{opportunityId}` | 200 `{"card", "description", "deadline", "refusal", "change", "application", "saved", "waiting"}` |
| UpdateOpportunity | `PUT /api/v1/opportunities/{opportunityId}` | 200 `{"status"}` |
| PublishOpportunity | `POST /api/v1/opportunities/{opportunityId}/publish` | 200 `{"status"}`, `waiting_for_check` |
| CloseOpportunity | `POST /api/v1/opportunities/{opportunityId}/close` | 204 |
| ApplyToOpportunity | `POST /api/v1/opportunities/{opportunityId}/applications` `{"introduction"}` | 200 `{"applicationId", "status", "conversationId", "introduction", "appliedAt"}` |
| ListOpportunityApplications | `GET /api/v1/opportunities/{opportunityId}/applications?status=&cursor=&limit=` | 200 `{"items", "nextCursor"}`, for the publisher |
| AcceptApplication | `POST /api/v1/opportunities/{opportunityId}/applications/{applicationId}/accept` | 200 `{"conversationId"}` |
| DeclineApplication | `POST /api/v1/opportunities/{opportunityId}/applications/{applicationId}/decline` | 204 |
| WithdrawApplication | `POST /api/v1/opportunities/{opportunityId}/applications/{applicationId}/withdraw` | 204 |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. While Opportunities is [switched off](SHARED_PARTS.md#feature-switches), every route answers 404. Lists have [pages](SAFETY.md#lists-in-pages).

## What a publisher enters

| Field | Rule |
| --- | --- |
| `title` | Up to 80 characters on one line |
| `description` | Up to 2,000 characters |
| `category` | A code from the list of categories: project collaboration, creative partnership, study, skill exchange, volunteering or networking |
| `workArrangement` | `in_person`, `remote` or `both` |
| `skills` | Optional, up to 10 codes from the list of skills |
| `areaCode` | A city or municipality. Required for `in_person` and `both`, optional for `remote`. |
| `deadline` | Optional, in the future, at most 180 days ahead |
| `communityId` | Optional, an active [community](#listings-of-a-community) of the publisher |
| `clientOpportunityId` | Only for creating: a random identifier from the app, the same for every attempt to save one draft |

- A wrong value answers 400 `invalid_input` with `field`.
- The title and description refuse phone numbers, email addresses and links with `contact_details_not_allowed`, against spam, and [banned words](SAFETY.md#banned-words) with `text_not_allowed`. Both name the `field`.
- A change sends every field again. What others see already [changes only after a check](CONTENT_CHANGES.md).

## States

```text
draft → waiting_for_check → published        staff approve it
waiting_for_check → draft                    staff refuse it, or the deadline of a new one passes first
published → expired                          its closing time has passed
draft, waiting or published → closed         by its publisher, with their account, or by staff
```

- A listing closes at its deadline, or 60 days after it was first published. `closesAt` says when. A later check does not give it more days. To keep it open longer, the publisher sets a deadline.
- Closed and expired are final.
- A draft can be written before staff approved a photo. Publishing needs the finished setup with an approved photo (409 `profile_incomplete` with `missing`).
- A person creates 3 listings in 24 hours (C33). The next one answers 429 `rate_limited` with `Retry-After`. This also holds for requests sent at once (tested).
- Repeating an action gives the same answer. Creating does so with `clientOpportunityId`: an attempt without an answer can be sent again, and neither makes a second draft nor uses up the limit (C57, tested with several at once). A repeated one saves nothing, also when its text differs.
- `GET /discovery/plan-allowance` says [how many are left](DISCOVERY_HOME.md#what-a-person-can-still-plan) before somebody fills in the form.

## The check by staff

Staff check every listing before others see it (C20), also those of a publisher they know.

- The listing is in the [waiting list](REPORT_REVIEW.md#the-waiting-list) of staff as `content_check` with `targetType` `opportunity`. They read, approve or refuse it with the [operations for communities](COMMUNITIES.md#the-check-by-staff). Their answer has `workArrangement`, `skills` and `closesAt` as well.
- Staff refuse requests for money, promises of income, loans and investments.
- While staff look at it, nothing in it can change (409 `waiting_for_check`), so they decide about exactly what will be shown. The publisher can still close it.
- A refused listing carries what staff wrote in `refusal`, for its publisher only. It can be changed and sent again.
- **A changed text is checked again.** Everything but the deadline and the community [waits for staff](CONTENT_CHANGES.md), while others read the approved version and can still apply.
- A listing whose closing time passes while it waits is not decided any more, and its publisher is told. It is a draft again.

## Who sees what

| Person | Sees |
| --- | --- |
| The publisher | Everything, always |
| Everyone else | A published listing until it closes |

- Looking around needs no finished setup (C5).
- The list is narrowed by up to 10 categories, up to 10 skills of which one is enough, one area and one arrangement. `in_person` and `remote` also find listings that allow both.
- The publisher is named by the display name. The username and the photo are there only while the person [appears in People](PEOPLE.md) for the reader.
- After a block, neither person finds the other's listings.
- Everything a person may not see answers 404 `not_found`.

## Applications

```text
pending → accepted, declined          the publisher answers
pending → withdrawn → pending         the applicant takes it back, and may apply again
pending → withdrawn                   a block, a closed account, or staff remove the listing
```

- **One for each person and listing.** Applying again answers the first application unchanged while it waits or once it is accepted, also when an app sends it twice at once (tested).
- `introduction` is required, up to 200 characters. Banned words are refused with 400 `text_not_allowed`. Contact details are allowed, because only the publisher reads it.
- Applying needs the finished setup with an approved photo (409 `profile_incomplete`), and a profile that appears in People (409 `profile_hidden`), so the publisher can see who asks. This is the rule of C13 for connection requests.
- 409 `listing_closed` when the listing closed while the person was writing.
- After a decline the same person cannot apply to this listing again (C33). A person who withdrew can, three times in all. Then the answer is 409 `already_applied`.
- A person sends 20 applications in 24 hours (C33), also when several are sent at once (tested).

**Who learns of it.** Only the publisher reads the applications. Everyone else gets 404 for the list, so an applicant never learns of others or their number. An applicant sees their own in `application` of the listing, with the `introduction` they sent and `appliedAt` (C57). The introduction is null after staff removed it. The publisher finds the number of applications without an answer in `waiting` of the listing, and nobody else does. `GET …/applications` lists the waiting ones, or with `status` those that were accepted or declined. A person who is blocked, suspended or leaving is left out. Withdrawn ones are not listed.

**The answer.**

- Accepting opens the [private chat](CHAT.md#when-a-private-chat-is-open) of the two people, or continues the one they have, and `conversationId` leads to it. It connects nobody. The chat stays open until a block, or until one of them leaves it.
- Several people can be accepted. The listing stays open until its publisher closes it.
- The publisher can answer after the listing closed, for 30 days. Then applications without a yes are removed.
- Declining tells the applicant, without a reason, and opens nothing.
- An answer and a withdrawal at the same moment leave one result (tested). The later one gets 409 `application_closed`.

**What ends one.** A [block](SAFETY.md#blocking) withdraws the waiting application between the two, whoever made it, and closes their chat. Nobody is told. An account that closes withdraws what it sent and what it did not answer.

## Listings of a community

- A member of an active [community](COMMUNITIES.md) shares a listing with it by `communityId`. `GET /api/v1/opportunities?community=` is the list on its page. It is empty for a person who may not see the community.
- The listing stays public and in the general list as well. The card names the community only to people who may see it.
- It is on the page while its publisher is a member. After that it goes on without the community's name.
- A draft of a publisher who left cannot be published for that community: 409 `not_in_community`.

## Notifications

| `type` | Told | Taken back when |
| --- | --- | --- |
| `opportunity_approved`, `opportunity_refused` | The publisher | — |
| `opportunity_change_approved`, `opportunity_change_refused` | The publisher, about a [change](CONTENT_CHANGES.md) | — |
| `opportunity_changed` | Applicants who wait or were accepted, when staff approved a change | — |
| `opportunity_check_expired` | The publisher, when the closing time passed before staff decided | — |
| `opportunity_closing` | The publisher, 24 hours before it closes, or 2 hours before when a day is over already | It closes, or its closing time moves |
| `application_received` | The publisher, once for all who wait | Nobody waits any more |
| `application_accepted`, `application_declined` | The applicant | — |

`subjectId` is always the listing. The background service that reminds of [activities](ACTIVITIES.md#notifications) also looks every minute for listings to remind of, to expire and to give back unchecked. Several servers may run it, and each listing is handled once. Every read and action compares the time itself, so a late service changes nothing else.

## Accounts that close

When an account is deactivated, suspended, banned or about to be deleted, a database trigger closes the listings that others knew at once (C25), and every application that waits, sent or received, is withdrawn. They do not return with the account. A new one that waits for its first check is kept as a draft is, and staff do not see it meanwhile.

## Reports and saved items

- The [report](SAFETY.md#reports) target `opportunity` is for everyone but the publisher. It copies the publisher's public profile with the title and the description. A listing that was public can be reported for as long as it exists.
- The target `opportunity_application` is for the publisher who received it. It copies the applicant's public profile with the introduction and the title of the listing.
- "Hide content" by [staff](REPORT_REVIEW.md) closes the listing and shows it to nobody, its publisher included. Its waiting applications are withdrawn. For an application, the introduction is taken away and the application stays.
- A listing can be [saved](SHARED_PARTS.md#saved-items). The list shows its title, category and area while the person may see it.

## Data

Migration `040_opportunities.sql` adds the tables below with the two lists of choices, functions and triggers, and widens notifications, reports and the check by staff. It changes no existing data, and an older API version keeps working beside it. Migration `041_opportunity_applications.sql` adds the applications in the same way. Migration `062_opportunity_drafts.sql` adds the identifier that the app gives a draft.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Listing: texts, category, skills, arrangement, area, times | Finding people to work or learn with | See [above](#who-sees-what) | The publisher's account is deleted. A closed draft goes after 30 days. |
| Application: introduction, title of the listing on that day, state, times | Asking to work or learn together | The applicant without other applicants, and the publisher | 30 days after the listing closed. An accepted one until one of the two accounts is deleted. |
| Check: a copy of what was sent, the decision | Judging a listing | Staff | 12 months after the decision, or until the publisher's account is deleted |

Logs never contain a text or a person.

The new role `wecan_opportunities` in [tools/sql/opportunities-role.sql](../../../tools/sql/opportunities-role.sql), connected through ConnectionStrings__WeCanOpportunities, cannot change the state of a listing, and reaches no birth date, full name, contact, connection, block, message, report or check. It opens a chat only through the database function that WE CAN NOW uses, and reads which chat belongs to an application. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts it.

## To be confirmed by the owner

- The list of 40 skills.
- The longest deadline of 180 days, and an area for work that is possible both ways.
- An introduction is required, and a hidden person has to appear in People before applying.
- A person who withdrew can apply to the same listing three times in all.

## App review

- An application needs the other person's yes before a chat opens, and can be reported.
- Staff check every listing before others see it, and act on reports within 24 hours (Apple guideline 1.2).
- The app takes no money and offers no paid work, loans or investments (guidelines 3.1 and 3.2).

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies all migrations, among them 040, 041 and 062, creates the role and adds ConnectionStrings__WeCanOpportunities to `.env` without changing other values. Switch Opportunities on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). A publisher with an approved [photo](PHOTOS.md#local-testing), a second person and a [staff account](STAFF_ACCOUNTS.md#local-testing) are needed. Then use the Postman folder "25. Opportunities".
