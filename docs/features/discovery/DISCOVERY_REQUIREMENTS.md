# WeCan Discovery requirements

**Status — Approved by the owner on 2026-12-24. Built so far: the [Discovery profile](DISCOVERY_PROFILE.md), [Safety](SAFETY.md), [connections and notifications](CONNECTIONS.md), [chat](CHAT.md), [staff accounts](STAFF_ACCOUNTS.md), [report review](REPORT_REVIEW.md), [photos and covers](PHOTOS.md), [People](PEOPLE.md), [WE CAN NOW](NOW.md), [Activities](ACTIVITIES.md), [Communities](COMMUNITIES.md), [Events](EVENTS.md), [Places](PLACES.md), [Opportunities](OPPORTUNITIES.md), [phone alerts](PHONE_ALERTS.md), the [first screen and My Discovery](DISCOVERY_HOME.md), the [search](SEARCH.md), and the [feature switches and saved items](SHARED_PARTS.md). The [launch checks](LAUNCH_CHECKS.md) say what was tested across all of them, and the [readiness page](MODULE_2_LAUNCH_READINESS.md) what is still needed before launch. The decisions of 2026-12-25 are built too.** [Section 2](#2-confirmed-decisions) holds the owner's own decisions and [section 19](#19-small-defaults) the small defaults.

Discovery is Module 2. It helps a person find other people and things to do together. Three pages describe it:

| Page | Says |
| --- | --- |
| This page | What the backend must do, and which decisions are confirmed |
| [User journeys](DISCOVERY_JOURNEYS.md) | What a person does, step by step, in each feature |
| [Design](DISCOVERY_DESIGN.md) | Tables, routes, tests and the build order |

The source is the client's "WE CAN Discovery Build Guide", version 1.0 of 24 December 2026, called "the guide" here. The guide is itself a proposal. Work follows the [coding standard](../../CODING_STANDARD.md) and [feature template](../../FEATURE_TEMPLATE.md).

**How to read the rules.** A value marked *(guide)* comes from the client's guide. A value marked *(suggested)* fills a gap in the guide. C33 confirmed the *(guide)* values and every default listed in section 19. A *(suggested)* rule that is not in that list was approved with these pages as a whole. "T5" points to a topic in section 18.

## 1. Scope

| Feature | A person's question | Main action |
| --- | --- | --- |
| People | Who would I like to meet? | Send a connection request |
| WE CAN NOW | Who is free right now? | Invite |
| Activities | What can I do with others? | Join, or ask to join |
| Events | What organized gatherings can I attend? | Register for free |
| Communities | Which ongoing groups fit me? | Join, or ask to join |
| Places | Where can I go? | Save, get directions, see what is on there |
| Opportunities | Who can I work or learn with? | Express interest |

All seven share one account, profile, area, block list, notification list and chat system.

**Out of scope:** payments, paid tickets, wearables, Fit 01, medical and fitness data, video calls and machine-learning recommendations. The guide's other exclusions also stay out: subscriptions, public live maps of people, exact distance to a person, required venue check-in, required swiping, compatibility percentages, automated face checks, a business self-service portal, QR check-in, waitlists, a paid job board, lending, fundraising and investment listings, and a reels or social feed.

## 2. Confirmed decisions

Only the owner's own decisions are listed here, with their date.

| # | Decision | Date |
| --- | --- | --- |
| C1 | The current stack and architecture stay: .NET 10, PostgreSQL and Clean Architecture. The guide's technology choices do not apply. | 2026-12-24 |
| C2 | All seven features launch together in the first public release. The guide's phases 1A, 1B and 1C may order the internal work only. None of the seven is deferred. | 2026-12-24 |
| C3 | Payments, paid ticketing, wearables, Fit 01, medical data, video calls, machine-learning recommendations and the other features the guide excludes stay out of scope. | 2026-12-24 |
| C4 | Requirements and design are written and approved before any code, migration or API contract change. | 2026-12-24 |
| C5 | Discovery setup happens when a person first needs it (T1). Before that they can look around Places, Events, Communities, Opportunities and public Activities. People and WE CAN NOW always need setup, and nobody appears to others until they choose to. | 2026-12-24 |
| C6 | Setup requires a goal, interests, an area, a photo and a bio (T1). Languages and showing the age are optional. | 2026-12-24 |
| C7 | Staff check every profile photo before others see it (T2). No outside checking service is used, to avoid its cost. The owner accepts that new people wait for this check, up to 24 hours (C22). This replaces two earlier answers of the same day: no check, then an automatic check. Staff do this for now: if the app grows, the owner plans to switch to an automatic check, with staff as backup. | 2026-12-24 |
| C8 | A person's area is a city or municipality, chosen from a list (T2). Others see its name. | 2026-12-24 |
| C9 | Dating is not part of the first release (T3). The other goals stay. | 2026-12-24 |
| C10 | Two people share one private chat, however they met (T4). It stays open while any of their links still allows it. | 2026-12-24 |
| C11 | A chat opened by WE CAN NOW closes for new messages 24 hours after the session ends, unless the two people connect (T4). Old messages stay readable. | 2026-12-24 |
| C12 | After a declined connection request, the sender can ask that person once more, after 30 days. A second decline is final for that sender (T4). The person who declined can still send a request. | 2026-12-24 |
| C13 | A person who finished setup but stays hidden can browse People. They must appear in People before sending a connection request (T5). | 2026-12-24 |
| C14 | A person chooses who sees each WE CAN NOW session: people nearby, or only their connections (T6). "Nearby" means eligible adults in the same city or municipality who finished setup and share a goal. | 2026-12-24 |
| C15 | A person accepts one WE CAN NOW invitation at a time. Accepting hides the session. They can show it again if the plan falls through (T6). | 2026-12-24 |
| C16 | The host chooses who sees an activity's meeting place: only accepted members, which is the default, or everyone (T7). | 2026-12-24 |
| C17 | Anyone with a finished profile can create events. Staff check a person's first event before it goes public. Later events appear at once (T8). | 2026-12-24 |
| C18 | Anyone with a finished profile can start a community. Staff approve each one before it opens (T9). | 2026-12-24 |
| C19 | Places come from OpenStreetMap, and the WeCan team fills gaps and corrects entries (T10). | 2026-12-24 |
| C20 | Staff check every opportunity before it goes public (T11). | 2026-12-24 |
| C21 | The admin dashboard will be ready before the public launch, and staff use it for all checks and reports (T12). | 2026-12-24 |
| C22 | Staff handle checks and reports within 24 hours, every day, weekends included (T12). | 2026-12-24 |
| C23 | Bios, posts and listings are filtered automatically against a list of banned words in English and Nepali, which staff can edit. Chats are not scanned and rely on reports and blocking (T12). | 2026-12-24 |
| C24 | At launch, phone notifications cover important things only: messages, requests, invitations, answers to them, changes or cancellations, and one reminder before a plan starts. Each type can be switched off. Everything else stays in the list inside the app (T13). | 2026-12-24 |
| C25 | When a host deletes or deactivates their account, their coming activities and events are cancelled at once and everyone is told. They stay cancelled if the host returns (T14). | 2026-12-24 |
| C26 | When a community's owner deletes or deactivates their account, the longest-serving admin becomes owner at once. With no admin, the community becomes read-only and closes after 30 days unless staff name an owner. An owner who returns is a normal member (T14). | 2026-12-24 |
| C27 | When an account's deletion completes after 30 days, the person's posts, replies and messages are deleted too. Others see "Message deleted" in their place. Staff keep a copy of anything that was reported (T14). | 2026-12-24 |
| C28 | Chats are kept for as long as the accounts exist, including NOW chats that closed for new messages (T14). | 2026-12-24 |
| C29 | Discovery opens in all of Nepal at launch (T15). This replaces an earlier answer of the same day, to open in one city first. | 2026-12-24 |
| C30 | People shows people from the whole country, with how far away they are (T5). [Section 5](#5-people) says how it is worked out. | 2026-12-24 |
| C31 | On launch day only Places is filled in advance. Events, communities, activities and opportunities start empty and grow with the people who join (T15). | 2026-12-24 |
| C32 | The owner's own team does the daily staff checks after launch (T15). | 2026-12-24 |
| C33 | The small defaults in [section 19](#19-small-defaults) and the values marked *(guide)* are approved (T16). | 2026-12-24 |
| C34 | Photos are stored with Cloudflare R2, chosen for its cost (T16). | 2026-12-24 |
| C35 | A profile has at most 4 photos (T2). | 2026-12-24 |
| C36 | One staff member does the checks at the start, every day, Saturdays and holidays included (T15). | 2026-12-24 |
| C37 | Only a manager can ban a person (T12). | 2026-12-24 |
| C38 | A profile photo must show the person's own face (T2). | 2026-12-24 |
| C39 | Limits: 100 profiles an hour; 20 connection requests a day, and 1 to the same person in 24 hours, a cancelled one included; photos of at most 10 MB and 10 uploads a day; activities of at most 7 days; events with at most 1,000 seats and at most 180 days ahead; 20 posts and 100 replies a day in communities; listings open for 60 days by default; 500 saved items. | 2026-12-25 |
| C40 | The banned words also apply to usernames and display names, at registration and at each change. Names that look like WeCan are protected. Staff can require a new name, without the usual waiting time and with a record. This extends C23. | 2026-12-25 |
| C41 | After a permanent ban, protected keyed codes of the verified contacts are kept for two years from the completed deletion of the account, and removed when the ban ends. No raw contacts and no tracking of devices. A phone number alone never bans anybody. People review each match. The time is a setting, and a lawyer checks this before it is switched on. | 2026-12-25 |
| C42 | A suspension lasts at most 90 days, and only managers ban or end a ban. Suspended and banned people learn why and until when, can appeal, and can delete their account after proving who they are, also on a web page. | 2026-12-25 |
| C43 | New reasons for reports: a person under 18, self-harm, child abuse, and a credible threat. A person looks at an urgent report within one hour, and imminent danger goes to a manager at once. Other reports keep the 24 hours of C22. No answer time is promised in public until enough staff exist. | 2026-12-25 |
| C44 | People are found by their exact username only. Shared goals do not matter for that. Visibility, eligibility, blocking, privacy, account status and limits always do. | 2026-12-25 |
| C45 | Each person can set quiet hours in their own time zone. Notices stay in the app, and nothing floods the phone afterwards. | 2026-12-25 |
| C46 | Managers switch features on and off through the dashboard, with a reason, a confirmation and a record. | 2026-12-25 |
| C47 | Changes of the title, description, category, external links or cover of something approved wait for staff, also for trusted organizers. The approved version stays visible. Date, time, seats and corrections of how a venue is written (capitals, spaces, punctuation) apply at once, and the people who take part are told. Any other change of a venue, such as another gate, another location or an unverified address, waits for staff. This replaces the free changes under C17 and C18. | 2026-12-25 |
| C48 | The new points of the client's policy document, such as fees, venue bookings and identity documents, come [later](MODULE_2_REVIEW.md#11-the-clients-policy-document). | 2026-12-25 |
| C49 | [Swiping](SWIPING.md) is added to People, for connecting with people and not for dating. Right means "connect", left means "not now", and both stay private. Two people who both swipe right are connected. The list and the connection request stay, and swiping has a switch of its own. | 2026-12-27 |
| C50 | A place can have [one photo](PLACES.md#the-photo-of-a-place). Only the team adds it: one that it took or has the right to use, never from Google Maps or another website, and with nobody recognisable in it. The app shows a credit when the licence asks for one. A refresh of OpenStreetMap never removes it. | 2026-12-28 |
| C51 | For the [WE CAN NOW](NOW.md) page: a running session can be made longer, up to the two hours it may have had from the start. The person whose invitation was accepted can take it back, which pauses the session. Whoever did not end an accepted plan is told. Requests, sessions and the match show what the meeting is about and whether the two are connected. This extends C15. | 2026-12-28 |
| C52 | For the [Plans page](DISCOVERY_HOME.md#my-discovery): a draft is saved once however often the app sends it. The app can list only what needs an answer, and shows how many go. A person learns beforehand whether they can join, how many plans they can still make, and whether staff will check their event. Members are told what changed in a plan. | 2026-12-28 |
| C53 | A person always sees their own age, in whole years, with their own Discovery profile, also while others may not see it. The birth date is never sent. | 2026-12-29 |
| C54 | The introduction of a connection request refuses phone numbers, email addresses and links, as a bio does, because a stranger reads it. Whoever received a request reads its introduction and end time with the sender's profile. | 2026-12-29 |
| C55 | In every chat, the others see who is typing, for about 5 seconds and never between blocked people. A sender can delete their own message for everyone; it keeps its place without its text, and a report made before keeps its copy. Each person can mute the phone alerts of one chat, and nobody else is told. | 2026-12-29 |
| C56 | A person's own list of communities shows the cover, the members and the new posts, as the card does. Each post and reply shows the role its author has now, to everybody who can read it. | 2026-12-29 |
| C57 | A listing is saved once however often the app sends it. An applicant reads what they sent, sees whose listing it was and opens the chat from their own list. The publisher sees how many wait, and the app how many new listings are left. | 2026-12-29 |

**Decisions from Module 1 that apply here:**

| Module 1 rule | Effect on Discovery |
| --- | --- |
| Accounts are for people aged 18 or over, by the server's UTC date, and the birth date is private | No second age question. Every feature is for adults. |
| Display name and username with their change rules | Discovery shows these names and has no name fields of its own |
| The full name is never published automatically | Discovery never shows it |
| Interests and location preferences wait for onboarding or feature use | They are asked here |
| Skipping optional onboarding must not block an account | A person without a Discovery profile keeps a working account |
| Location access is an optional permission, asked when needed | Everything must work without GPS |
| Consent history is versioned and can be withdrawn | Discovery consents use the same history |
| Suspended, deactivated, pending-deletion, deleted and banned states | Each hides the person from Discovery at once |
| Deletion can be cancelled for 30 days. Deactivation removes nothing. | Hosted plans and owned communities follow C25 and C26 |

## 3. Rules for every feature

1. **Eligible person.** Only an active account with a recorded birth date and an age of 18 or over can use Discovery or appear in it. Old accounts without a birth date are refused.
2. **Hidden first.** Nobody appears in People or NOW until they turn that on. Turning it off works immediately.
3. **Consent before contact.** A request, invitation or application never opens a private chat. Only the other person's acceptance does.
4. **Blocking wins** over every other rule, in every list, detail, link, invitation and message.
5. **No precise personal location.** For People and NOW, the backend stores only the chosen area, and shows its name. In People it also shows the rough distance between two areas (C30). No coordinates of a person, exact distance, movement or last-seen place.
6. **The server decides.** Age, visibility, membership, capacity and expiry are checked when a list is read and again when an action is taken.
7. **Same answer for hidden and missing.** A hidden, blocked, suspended or missing record gives the same 404. Nobody is told that they were blocked.
8. **Every record has one owner, a visibility and a lifecycle.** The app never sets a status directly.
9. **Real content only.** No invented people, places, ratings or listings in production.
10. **Times** are stored in UTC and shown in local time. Nepal is UTC+05:45. Activities and events also store their time zone.

### Permissions at a glance

| Action | Visitor without a profile | Discovery profile | Member or participant | Host, organizer or owner | Staff |
| --- | --- | --- | --- | --- | --- |
| Browse Places, Events, Communities, Opportunities and public Activities | Yes | Yes | Yes | Yes | Yes |
| Browse People and NOW | No | Yes | — | — | For review only |
| Send requests, join, register, apply | No | Yes | — | — | No |
| Create an activity, event, community or opportunity | No | Yes | — | — | No |
| Read a group's private content | No | No | Yes | Yes | Only for a report |
| Accept, decline or remove others | No | No | No | Own records only | No |
| Hide content or suspend an account | No | No | No | No | Yes, with a recorded reason |

Nobody signs up as staff through the app. Someone without a WeCan account sees nothing.

## 4. Discovery profile and onboarding

| Field | Rule | Shown to others |
| --- | --- | --- |
| Display name, username | From the account | Yes |
| Looking for | Required (C6), at least one intent | Yes |
| Interests | Required (C6). 1 to 10 from a fixed list *(suggested)*. | Yes |
| Area | Required (C6). One city or municipality from a list (C8). No GPS needed *(guide)*. | Name only |
| Bio | Required (C6). 20 to 300 characters *(suggested)*. | Yes |
| Languages | Optional *(guide)*, up to 5 *(suggested)* | Yes |
| Age | Shown only if the person allows it *(guide)* | A number of years |
| Photos | 1 required (C6), at most 4 (C35). Staff check each one first (C7). The first photo is the main one, shown in lists, and must show the person's own face (C38). The others may show the person in another way, but not only other people, cartoons or pets *(suggested)*. | Each after its own check |
| Birth date, full name, email, phone | Never shown | Never |

**Intents:** friendship, socializing, activities, study, fitness, exploration and professional networking. The guide also lists dating, which is left out at launch (C9). No gender or partner preference is collected.

"Fitness" is only an interest in exercising with others. No fitness or health data is collected.

Setup opens the first time a person taps People or NOW, or tries to join, register, apply or create (C5). A person can take part, or become visible, only when the required fields are filled and staff have approved the photo (C6, C7). Until then they can browse, and the app tells them that the photo is waiting. A notification tells them the result. One approved photo is enough to take part, and extra photos appear as they are approved *(suggested)*. Someone who changes their only approved photo keeps the old one until the new one is approved *(suggested)*.

## 5. People

- Hidden people can browse but not send requests (C13). Answering a request while hidden is allowed, and hiding does not cancel a request that was already sent *(suggested)*.
- The list shows eligible, visible people with at least one compatible intent. Filters: intent, interests, area, age range and language.
- An age filter returns only people who show their age, so a filter can never reveal a hidden age.
- Order: shared interests 35%, compatible intent 30%, area 20%, freshness 15% *(guide)*. The score is never shown.
- The list covers all of Nepal, and the area filter narrows it to one city (C30). Nearer people rank higher through the area part of the order.
- **Distance** is measured between the centres of the two chosen cities, in a straight line and rounded, such as "about 90 km away" *(suggested)*. Two people in one city see "In your city". GPS is never used, so nobody can work out where a person lives or is.
- An empty result offers a wider area. It never says how many people live there.
- Opening a profile checks everything again, so an old card cannot open a hidden profile.

### Connection requests

| Rule | Value |
| --- | --- |
| Introduction | Optional, up to 200 characters *(suggested)*, without contact details (C54) |
| Expiry | 14 days *(guide)* |
| Per pair | One pending request or one connection *(guide)* |
| Both ask each other | The second person sees the waiting request. It is never accepted silently *(guide)*. |
| After a decline | No notification to the sender. They can ask once more after 30 days, and never after a second decline (C12). |
| Removing a connection | Either person, at any time. The chat becomes read-only *(suggested)*. |

**States:** pending, accepted, declined, cancelled, expired, removed.

## 6. WE CAN NOW

| Rule | Value |
| --- | --- |
| Length | 30, 60, 90 or 120 minutes, starting now *(guide)* |
| Per person | One session at a time, even from two phones *(guide)* |
| Contents | Intents, optional category, short note of up to 140 characters *(suggested)*, area, and audience: people nearby or connections only (C14) |
| More time | The publisher can make a running session longer, up to 120 minutes from its start (C51) |
| Pause | Hides the session and stops new invitations. Waiting ones cannot be accepted while paused *(guide)*. The end time does not move *(suggested)*. |
| Invitation | One per person per session *(guide)*. The visitor invites and the publisher accepts. |
| Accepting | Opens a private chat for those two. It does not connect them *(guide)*. One at a time: accepting hides the session, and the publisher can show it again before the end time (C15). Either of the two can end an accepted plan, and the other is told (C51). Other waiting invitations cannot be accepted until then *(suggested)*. |

**Session states:** active, matched, paused, ended, expired. **Invitation states:** pending, accepted, declined, cancelled, expired, and released when the publisher shows the session again after a match.

Nothing can be invited or accepted after the end time, even when cleanup is late. The app can offer "make this an activity", which fills in a form and shares nothing until the person confirms.

## 7. Activities

| Field | Rule |
| --- | --- |
| Title, description, category, area | Required |
| Start, end, time zone | Required. The end is after the start and the start is in the future, at most 90 days ahead (C33), and it lasts at most 7 days (C39). |
| Meeting place | Optional public place, chosen from Places or typed *(suggested)*. Never a private home. Shown to accepted members only, unless the host shows it to everyone (C16). |
| Capacity | Host included *(guide)*, 2 to 50 *(suggested)* |
| Joining | Open, or the host approves *(guide)* |
| Visibility | Public, invite-only *(guide)*, or members of one community |
| Cost note | Information only. The app takes no money. |

**Activity states:** draft, published, completed, cancelled. "Full" and "in progress" are worked out from the numbers and the time. **Member states:** pending, accepted, declined, withdrawn, removed, invited.

- A pending request holds no seat. Two approvals for the last seat give exactly one member.
- Nobody joins after the start.
- A change of time or place notifies every member, who can leave without a reason.
- Capacity cannot go below the number of accepted members.
- A cancelled activity is read-only and leaves every list.
- Accepted members share a group chat.

## 8. Events

An event is organized for a wider audience and has registrations instead of host-approved members.

| Field | Rule |
| --- | --- |
| Title, category, description, organizer | Required |
| Start, end, time zone, area | Required |
| Venue | A place, or an online link shown only to registered people *(guide)* |
| Capacity and registration deadline | Capacity required. The deadline is optional and not after the start *(suggested)*. |
| Cover image | Optional. Checked by staff, like profile photos *(suggested)*. |
| Price | Always free |

**Event states:** draft, waiting for review, published, completed, cancelled. **Registration states:** confirmed, cancelled.

- An organizer's first event waits for a staff check before it goes public (C17). If it is refused, it returns to draft with the reason. The next one is checked again, until one is approved *(suggested)*.
- After staff remove an organizer's event for breaking the rules, their next event is checked again *(suggested)*.
- One registration per person. Repeating it uses no second seat, and capacity is never exceeded.
- The organizer sees registered people's display names only, never contact details.
- A cancelled event notifies everyone registered and stops registration.
- A "verified" badge appears only after staff verified the organizer.
- The guide gives events no group chat. The organizer can send an update to everyone registered *(suggested)*.

## 9. Communities

| Field | Rule |
| --- | --- |
| Name, description, category, rules | Required |
| Scope | Local, regional or global *(guide)*. A local one needs an area. |
| Visibility | Public, private (listed, content for members only) or invite-only (never listed) |
| Joining | Open, or by approval |
| Cover image | Optional. Checked by staff, like profile photos *(suggested)*. |

| Role | Can do |
| --- | --- |
| Owner | Everything, including roles, transfer and closing the community |
| Admin | Edit details, answer requests, remove members, moderate posts |
| Moderator | Moderate posts |
| Member | Read, post, reply, leave, report |

**Membership states:** pending, accepted, declined, left, removed, banned *(suggested)*. **Community states:** draft, waiting for review, active, read-only without an owner (C26), closed, removed by staff. Each new community waits for staff approval (C18). If refused, it returns to draft with the reason.

- Members can write text posts and replies. There are no reels, likes or public feed.
- Someone who is not a member never sees private posts or the member list, by search, link or identifier.
- Removed members lose access at once.
- The owner must hand over before leaving a community that has other members *(guide)*. Deleting or deactivating an account is never refused for this reason: the app first reminds the owner to pick a successor, and otherwise C26 applies.
- Members can link activities and events. A link never makes a private community visible.

## 10. Places

| Field | Rule |
| --- | --- |
| Name, category, address, area | Required |
| Position | Public venues only, when the source allows it |
| Source and last checked date | Required and shown |
| Opening hours, facilities, photos | Only when the source provides them legally |
| Ratings and prices | Only if licensed and labelled |

- Entries come from OpenStreetMap, and the team adds and corrects them (C19). Nothing is scraped or invented.
- The app shows the OpenStreetMap credit wherever its data appears.
- A correction by the team is kept when the OpenStreetMap data is refreshed *(suggested)*.
- A place page shows its public activities and events. It never shows who is there or claims free seats.
- Directions open the phone's own map app.
- People can save a place and report a wrong entry. Suggesting new places is not part of the launch.
- Places are stored by WeCan, so the list works when OpenStreetMap cannot be reached. Only the refresh waits.

**States:** draft, listed, needs checking, hidden.

## 11. Opportunities

**Categories (guide):** project collaboration, creative partnership, study, skill exchange, volunteering and networking.

| Field | Rule |
| --- | --- |
| Title, category, description | Required |
| Skills | From a list, up to 10 *(suggested)* |
| Work arrangement | In person, remote or both. In person needs an area. |
| Deadline | Optional. Without one, the listing closes after 60 days *(suggested)*. |

**Listing states:** draft, waiting for review, published, closed, expired, removed by staff. Every listing waits for a staff check (C20). If refused, it returns to draft with the reason. Changing the text of a published listing sends it back for a check *(suggested)*. **Application states:** pending, accepted, declined, withdrawn.

- One application per person per listing, even when the app retries.
- Only the publisher reads applications. Applicants never see each other or their number.
- Accepting opens a private chat for those two. Declining opens nothing.
- A closed or expired listing takes no applications. Existing chats stay open.
- Requests for money, promises of income, loans and investments are refused by rule and can be reported.
- A person can apply again after withdrawing, but not after being declined.

## 12. Chat

Text only. No photos, files, voice or calls.

| Chat | Opens when | Members | New messages stop when |
| --- | --- | --- | --- |
| Private | A connection request, NOW invitation or application is accepted | Exactly two | One blocks or leaves, or the last link ends: a connection is removed *(suggested)*, or 24 hours pass after a NOW session (C11). An accepted application keeps the chat open *(suggested)*. |
| Activity group | An activity is published | Accepted members | A member leaves or is removed, or 7 days after the end *(suggested)* |

- Two people have one private chat, whether they met through a request, NOW or an opportunity (C10). The guide ties each chat to its context instead. A second acceptance reopens or continues the same chat, which notes how they met.
- A message has up to 2,000 characters *(suggested)*. The same message sent twice because of a weak network is stored once.
- The sender can delete a message for everyone, each person can mute a chat, and the others see who is typing (C55).
- Communities have posts, not chat. Events have organizer updates, not chat.
- Messages arrive live while the app is open. After a lost connection the app reads what it missed.

## 13. Notifications

| Feature | Notifies about |
| --- | --- |
| People | Request received, request accepted |
| NOW | Invitation received, invitation accepted, accepted plan cancelled, session about to end |
| Activities | Join request, accepted, declined, changed, cancelled, reminder |
| Events | Approved or refused by staff, registered, changed, organizer update, cancelled, reminder |
| Communities | Approved or refused by staff, join request, accepted, reply to own post, role changed |
| Opportunities | Approved or refused by staff, application received, accepted, declined, listing about to close |
| Chat | New message, grouped per chat |
| Safety | Result of an own report, action on own content |

A notification refers to a record and never copies message text. Nothing arrives from a blocked person. Phone notifications are opt-in, cover only the important types (C24), and never show the text of a message. How they work is in [PHONE_ALERTS.md](PHONE_ALERTS.md).

## 14. Safety

**Block.** No reason asked, and the other person is not told. In both directions, at once:

- neither finds or opens the other's profile, sessions, activities, events or listings;
- pending requests, invitations and applications between them are cancelled, and a connection ends;
- their private chat closes for new messages;
- in a shared group or community, each stops seeing the other's messages and posts. Neither is removed, but the host or admin can remove a member.

Unblocking restores nothing.

**Report.** Any profile, message, session, activity, event, community, post, place or listing can be reported. Reasons *(guide)*: harassment, impersonation, scam, unsafe activity, objectionable content and incorrect place data. Since C43 also: a person under 18, self-harm, child abuse and a credible threat. A report keeps a copy of the reported text. Only authorized staff can read it. The reported person never learns who reported them.

**Text filter (C23).** The filter covers bios, activity, event, community and opportunity texts, posts, replies and organizer updates. A refused text is not saved, and the app asks the person to change it. Notes sent with requests, invitations and applications are filtered too *(suggested)*. Private and group chats are never scanned.

**Staff** can hide content, warn, suspend and lift a suspension. Only a manager can ban (C37). Suspended and banned people read why, appeal and delete their account on the [account page](../users/ACCOUNT_PAGE.md) (C42). A banned person who [comes back](RETURN_AFTER_BAN.md) with the same verified contact is looked at by a manager (C41). With one staff member at the start (C36), the manager covers for them and takes cases about them or their connections *(suggested)*. Every action records who, when and why. Checks and ordinary reports are handled within 24 hours, every day (C22). A person looks at an urgent report within one hour, and managers hear at once when somebody may be in danger (C43).

## 15. How the seven features work together

| From | To | What happens | Privacy rule |
| --- | --- | --- | --- |
| People | Chat | An accepted request opens a chat | Both people agreed |
| People | Activities | A host can invite connections to an invite-only activity | Only existing connections |
| NOW | Activities | "Make this an activity" fills in the form | Nobody is added or named automatically |
| NOW | People | After meeting, either can send a normal connection request | A NOW chat never connects them |
| NOW | Places | The app suggests public places in the area | Never shows that a person is at a place |
| Activities, Events | Places | A plan can use a place, and the place lists its public plans | Private plans, and activities with a hidden meeting place, never appear |
| Communities | Activities, Events | Members can create plans for everyone or for members only | Member-only plans never appear outside |
| Activities | People | Co-members can open each other's profile and send a request | A hidden profile shows only the display name |
| Events | People | Registering never adds a person to People | Other registered people are not listed |
| Opportunities | Communities | A community can share a listing with members *(suggested)* | Applicants stay private |
| Any | Saved, My Discovery | One list of saved items, and one of a person's own requests, plans, groups and applications | Checked again on each read |

**Keeping similar things apart:**

| | NOW | Activity | Event | Community | Opportunity |
| --- | --- | --- | --- | --- | --- |
| Time | Minutes, up to 2 hours | One date | One date | Ongoing | Until closed |
| Who | One person | Host and small group | Organizer and registrants | Members | Publisher and applicants |
| Example | Coffee now | Badminton on Saturday | A meetup for 30 people | Photography club | Photographer wanted |

## 16. Acceptance scenarios

| Feature | Scenario | Expected result |
| --- | --- | --- |
| All | A suspended account, or one without a birth date, opens Discovery | 403, no data |
| All | A list is empty in the chosen city | It says so honestly and offers the next step: look in all of Nepal, or create the first one *(suggested)*. No invented entries. |
| Profile | Asha finished setup and the photo waits for staff | Asha can browse. Requests, joining and appearing in People are refused with the reason. |
| Profile | Someone adds a fifth photo | Refused, and the app says that 4 is the most |
| Profile | One photo is approved and two still wait | The person can take part. Others see only the approved one. |
| Profile | The main photo shows a cartoon or only another person | Staff refuse it with that reason |
| Safety | A staff member who is not a manager tries to ban a person | Refused. They can suspend and pass the case on. |
| Profile | Staff refuse the photo | Asha is told why and can add another. Nobody else saw it. |
| All | GPS permission is refused | Everything works with a chosen area |
| All | A blocks B, and B uses an old card, link or identifier | Same 404 as a missing record |
| All | A feature is switched off before launch | Its routes give 404, and no other feature shows its content |
| Onboarding | A person closes the app half-way | Saved answers are kept and they stay hidden |
| Onboarding | A person turns visibility on with a required field missing | Refused, with the missing fields named |
| People | A person asks for the dating goal directly through the API | Refused as an unknown goal |
| People | A hidden person sends a connection request | Refused, and the app offers to turn their profile on |
| People | Two people send each other a request at the same moment | One pending request, accepted only by an explicit answer |
| People | A request is declined | No chat, and no notification to the sender |
| People | Someone declined twice by the same person asks a third time | Refused with the same answer as for a person who cannot be contacted |
| People | A 14-day-old request is accepted while cleanup is late | Refused as expired |
| NOW | A stranger opens a connections-only session by identifier | 404 |
| NOW | Two phones start a session at the same moment | One active session |
| NOW | A session ended a second ago | Not listed, and inviting or accepting is refused |
| NOW | Two people write 24 hours after their session ended, without connecting | Refused. Old messages stay readable. |
| NOW | They connect before the 24 hours are over | The same chat stays open |
| NOW | The publisher accepts two invitations at the same moment | One accepted, one refused |
| NOW | The publisher shows the session again while the accepted person cancels | The plan ends once, and one of them is told |
| NOW | The publisher asks for more time after the end | Refused as ended |
| NOW | The publisher pauses while an invitation is being accepted | Either accepted before the pause, or refused. Never both. |
| Activities | Two people are approved for the last seat | One accepted, one told it is full |
| Activities | A person who is not accepted opens an activity with a hidden place | The city is shown, and the app says that members see the place |
| Activities | A member is removed | No access to new messages |
| Activities | The host cancels | Every member is told, and it leaves every list |
| Events | A new organizer publishes their first event | It waits for review, and only the organizer and staff see it |
| Events | A first event's start time passes while it waits | It never goes public, and the organizer is told. The app warns when a first event starts in less than 24 hours *(suggested)*. |
| Events | The same registration is sent three times | One registration, one seat |
| Events | Two people take the last seat at once | One confirmed, one told it is full |
| Events | Someone who is not registered asks for the online link | Not returned |
| Communities | A new community waits for approval | Only its owner and staff see it, and nobody can join |
| Communities | A non-member opens a private post by identifier | 404 |
| Communities | A person with a pending request posts | Refused |
| Communities | The only owner leaves while members remain | Refused until ownership moves |
| Communities | A member-only event is at a public place | It does not appear on the place page or in search |
| Places | OpenStreetMap cannot be reached during a refresh | Stored places stay as they were, and nothing is made up |
| Places | A refresh changes an entry that the team corrected | The correction stays, and staff see the difference |
| Places | A place is hidden by staff after activities used it | The activities stay, with the place name as text |
| Opportunities | A new listing waits for its check | Only the publisher and staff see it, and nobody can apply |
| Opportunities | An application is sent twice | One application |
| Opportunities | An applicant asks for another person's application | 404 |
| Opportunities | Someone applies after the deadline | Refused |
| Chat | Someone subscribes to a chat they are not in | Refused, nothing delivered |
| Chat | A member is blocked while both are online | New messages stop at once in both directions |
| Notifications | A person switched off reminders | No phone reminder. The list inside the app still shows it. |
| Notifications | A chat message arrives while the phone is locked | The alert says that there is a new message, without its text |
| Safety | Someone saves a bio with a banned word, in capitals or with extra spaces | Refused, and nothing is saved |
| Safety | The same word is sent in a chat | Delivered, and it can be reported |
| Safety | Staff act on a report | The action and its reason are recorded, and only staff can read them |
| Account | A host with two coming activities asks to delete their account | Both are cancelled at once, and every member is told |
| Account | That host cancels the deletion a week later | The account is back, and the activities stay cancelled |
| People | Asha in Kathmandu sees Bikash in Pokhara | The card shows Pokhara and a rounded distance between the two cities |
| People | Two people chose the same city | "In your city", with no number |
| Account | A community owner with two admins deactivates their account | The longest-serving admin is owner at once and is told |
| Account | The same, but the community has no admin | Members can read but not post. It closes after 30 days unless staff name an owner. |
| Account | A deletion completes | Profile, photo, posts, replies and messages are gone. Others see "Message deleted", and other people's replies stay. |

## 17. Gaps, conflicts and outside dependencies

### Conflicts

| # | Conflict | Topic |
| --- | --- | --- |
| 1 | The guide recommends launching People, NOW and Activities first. C2 replaces this. Launch now waits for all seven, so it comes later, and more has to be reviewed by staff from day one. | Settled by C2 |
| 2 | The [roadmap](../../ROADMAP.md) puts the admin dashboard last. Staff must review reports, first events (C17), communities (C18), opportunities (C20) and place entries (C19) from the first day. C21 settles this: the dashboard is finished before launch, and its staff checks are built first. | Settled by C21 |
| 3 | A community owner must hand over before leaving, but Module 1 lets anyone delete their account at any time. An admin takes over, so neither rule blocks the other. | Settled by C26 |
| 4 | Deleting and deactivating an account can both be undone. Cancelling a host's plans cannot. The owner accepts this (C25), and the app says so before the person confirms *(suggested)*. | Settled by C25 |
| 5 | A photo is required (C6), so photo storage and the staff check must work before anyone can use People, NOW or join anything. People may wait up to 24 hours on their first day (C7), so some may not come back. | Accepted by the owner in C7. Numbers are watched after launch. |
| 6 | The guide says "publish after applicable moderation" for events and does not say who checks or how fast. C17 limits this to each organizer's first event. The owner's team checks (C32), within 24 hours (C22). | Settled by C17, C22 and C32 |
| 7 | [Apple's guideline 1.2](https://developer.apple.com/app-store/review/guidelines/) says that apps with user content must filter objectionable material before it is posted, and offer reporting with timely responses, blocking and contact details. [Google Play](https://support.google.com/googleplay/android-developer/answer/9876937?hl=en) asks for effective moderation, reporting and blocking. C7 covers photos, checked by staff before they are shown. C23 covers bios, posts and listings. Chats are not scanned, so Apple may ask how they are handled. The answer is reports, blocking and a 24-hour response (C22). | Settled by C7, C22 and C23 |
| 8 | The guide advises a pilot in a small area. The owner chose all of Nepal (C29), so some cities may show few people and plans at first. | Settled by C29 and C31. Empty lists therefore need helpful screens. |

### Missing from the guide

- Gender and "who I want to meet", without which dating cannot work. Not needed at launch (C9).
- What a person can do before finishing a profile. Settled by C5.
- Asking or applying again after a decline. Settled for connection requests by C12, and for applications by C33.
- Whether a chat survives the end of a connection, a session or a listing. Settled for NOW by C11.
- Repeating activities, such as a weekly run. Not at launch (C33). The same applies to events *(suggested)*.
- How long messages, reports and old plans are kept. Settled for chats by C28. The guide asks for no fixed endless storage, so the limit is a setting that starts as "none" *(suggested)* and can be shortened later. Settled for report copies and old plans by C33.
- What happens to hosted plans and communities when an account ends. Settled by C25 and C26.
- Which languages the lists and app texts use. The lists carry English and Nepali names *(suggested)*. App texts belong to the Flutter app.

### Places sources compared (checked 2026-12-24)

| Source | Cost | May WeCan store it? |
| --- | --- | --- |
| [Google Places](https://developers.google.com/maps/billing-and-pricing/pricing) | 5,000 text searches (Pro) a month free, then $32 per 1,000. Details are billed separately. | [No](https://developers.google.com/maps/documentation/places/web-service/policies), except the place identifier, and coordinates for 30 days. Names and addresses are fetched again each time. |
| [OpenStreetMap](https://www.openstreetmap.org/copyright/en.html) | No licence fee | Yes, with a visible credit. A changed copy of the data that WeCan distributes has to carry the same licence, which needs a legal check. |
| A list made by the team | Staff time | Yes |

How well each source covers cities in Nepal has not been tested.

### Photo services compared (checked 2026-12-24)

| Service | Price | Note |
| --- | --- | --- |
| [Amazon Rekognition](https://aws.amazon.com/rekognition/pricing/) (check) | About $1 per 1,000 photos. 1,000 a month free for the first 12 months. | WeCan already plans to use Amazon for email |
| [Google Cloud Vision](https://cloud.google.com/vision/pricing) (check) | $1.50 per 1,000 photos. The first 1,000 each month are free. | |
| [Azure AI Content Safety](https://azure.microsoft.com/en-us/pricing/details/content-safety/) (check) | 5,000 photos a month free. The paid price could not be read. | |
| [Amazon S3](https://www.vantage.sh/blog/cloudflare-r2-aws-s3-comparison) (storage) | About $0.023 per GB stored a month and $0.09 per GB delivered | United States prices from a 2024 article. To be checked again for the chosen region. |
| [Cloudflare R2](https://developers.cloudflare.com/r2/pricing) (storage) | $0.0185 per GB stored a month, 10 GB free. Delivery is free. | A second provider to manage |

The owner chose a check by staff instead of a paid or outside check (C7). The check rows stay here for the planned switch if the app grows. Prices are compared again then.

### Outside dependencies

| Need | For | Status |
| --- | --- | --- |
| Flutter app screens for all seven features | Launch | Not started |
| OpenStreetMap data for all of Nepal | Places | Chosen (C19). The import is [built](PLACES.md#the-refresh). [Before launch](PLACES.md#before-launch): test how complete it is in Nepal, which matters more now that Places is the only content on day one (C31), and a legal check of the licence. |
| A Cloudflare account for image storage | Photos and covers | Chosen (C34). The account is needed before launch; [how to set it up](PHOTOS.md#setting-up-cloudflare-r2). |
| Push service and store accounts | Phone notifications, needed at launch (C24) | The sending is [built](PHONE_ALERTS.md). It waits for the app, a [Firebase setup](PHONE_ALERTS.md#setting-up-firebase) and the Apple membership. |
| Official list of Nepal's areas with Nepali names and the centre of each | Area choice | To be sourced and checked |
| Named people to review reports every day, weekends included (C22) | Launch | The owner's team (C32), one person at the start (C36). To be named before launch, with a manager. If that person is ill and nobody covers, the 24-hour rule is missed. |
| Legal and privacy review, updated terms and privacy policy | Launch | Not started |
| Hosting that keeps live connections open | Chat | Hosting not chosen |

## 18. Decisions to make

Every topic was decided on 2026-12-24. The answers are in section 2.

| Topic | Questions | State |
| --- | --- | --- |
| T1 Overall journey and onboarding | When does Discovery setup happen, and what can a person see before it? Which fields are required? | Decided: C5, C6 |
| T2 Profile and privacy | How are photos checked, and how exact is an area? | Decided: C7, C8. The rest moved to T16. |
| T3 Dating | Does dating launch? | Decided: C9 |
| T4 Connections and chat | One chat per pair or per context? Decided: C10. When does a NOW chat close? Decided: C11. Asking again after a decline? Decided: C12. | Done. Smaller rules moved to T16. |
| T5 People | Can hidden people browse? Decided: C13. How far does the list reach? Decided: C30. | Done. Filters and daily limits moved to T16. |
| T6 WE CAN NOW | Who can see a session? Decided: C14. How many invitations can be accepted? | Decided: C15 |
| T7 Activities | Who sees the meeting place? | Decided: C16. Group size, how far ahead, inviting others and repeating plans (proposed: not at launch) moved to T16. |
| T8 Events | Checked before or after publishing? Who can organize? | Decided: C17. Organizer updates moved to T16. |
| T9 Communities | Who can create one? | Decided: C18. The guide's roles and text posts moved to T16. |
| T10 Places | Paid provider, open data or a list made by the team? | Decided: C19. Letting people suggest places (proposed: not at launch, only reports of wrong entries) moved to T16. |
| T11 Opportunities | Checked before publishing? | Decided: C20. Applying again and the closing time moved to T16. |
| T12 Safety and staff | Which staff tool? Decided: C21. How fast? Decided: C22. How are texts filtered? | Decided: C23 |
| T13 Notifications | Push at launch? Reminders? What can be muted? | Decided: C24 |
| T14 Data and account endings | Hosted plans of a closed account? Decided: C25. Its communities? Decided: C26. Its messages and posts? Decided: C27. How long chats are kept? Decided: C28. | Decided: C25 to C28 |
| T15 Launch | Who does the staff checks? Decided: the owner's team, C32. Where first? Decided: all of Nepal, C29. What must be there on day one? Decided: only places, C31. | Done. One person at the start, C36. |
| T16 Small defaults | The list of small rules? Decided: C33. Who checks photos? Decided: staff, C7. Which service stores them? Decided: Cloudflare, C34. | Done |

## 19. Small defaults

**Confirmed on 2026-12-24 (C33).** These are the smaller rules in one list. Each one can still be changed on its own. Where a section above differs, this list wins.

| Topic | Default |
| --- | --- |
| Profile | 1 to 10 interests, a bio of 20 to 300 characters, up to 5 languages and up to 10 skills. Phone numbers, email addresses and links are not allowed in a bio. The area can be changed at any time. |
| Photos | If staff remove a person's only approved photo, they add another before taking part again. Cover images are checked too. |
| Hidden or returning | Hiding does not cancel a request already sent. After reactivating an account, the profile stays hidden until the person turns it on. |
| People | Distance is rounded and measured between the two cities. An introduction has up to 200 characters. A request expires after 14 days. |
| NOW | The note has up to 140 characters. Pausing does not extend the end time. |
| Activities | 2 to 50 people, starting at most 90 days ahead and lasting at most 7 days (C39). The host can invite connections, and members cannot. No repeating activities at launch. |
| Events | At most 1,000 seats, starting at most 180 days ahead (C39). Registration closes at the start unless the organizer sets an earlier time. Organizers can send updates to everyone registered, without a group chat. After staff remove an event for breaking the rules, that organizer's next event is checked again. A [changed text, link or venue](CONTENT_CHANGES.md) of a published event waits for a check (C47). |
| Communities | Roles are owner, admin, moderator and member. Text posts and replies only. The posts of someone who leaves stay under their name, and they can delete them. |
| Places | People can report wrong details, but not suggest new places at launch. The team's corrections survive a data refresh. |
| Opportunities | A listing without a deadline closes after 60 days. A [changed text of a published listing](CONTENT_CHANGES.md) waits for a check while the approved one stays (C47). A person can apply again after withdrawing, but not after being declined. |
| Chat | Up to 2,000 characters a message. The chat becomes read-only when a connection is removed. An activity's group chat closes 7 days after the activity ends. |
| Daily limits per person | 20 connection requests, 20 NOW invitations, 20 applications, 10 ordinary and 30 urgent reports, 5 activities, 3 events, 3 listings and 1 community. From C39: 1 connection request to the same person, 10 photos, 20 posts and 100 replies in communities. An hour: 100 profiles. In all: 500 saved items. |
| Keeping times | A report's copy is deleted 12 months after the case is closed. Finished plans stay in the history of the people who took part, for as long as their accounts exist. |
| Staff | Nobody handles a report about themselves or a connection: the manager takes it. Urgent reports come first. |
| Empty lists | The app says that a list is empty and offers all of Nepal, or creating the first one. |
