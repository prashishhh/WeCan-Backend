# WeCan Discovery requirements

**Status — Proposed for owner review, 2026-12-24. Nothing here is built. Rules marked "Proposed" are defaults that wait for the owner's answer in [section 13](#13-open-questions).**

Discovery is Module 2. It helps a person find other people and things to do together. This page says what the backend must do. The [design](DISCOVERY_DESIGN.md) says how, with routes, tables and the build order.

It is based on the client's "WE CAN Discovery Build Guide", version 1.0 of 24 December 2026, which is itself a proposal. Where that guide names a technology, this repository's stack and [coding standard](../../CODING_STANDARD.md) apply instead. The owner confirmed on 2026-12-24 that the stack and architecture stay the same.

## 1. Scope

| Part | Contents | State |
| --- | --- | --- |
| Foundation | Discovery profile, block and report, connection requests, notifications, text chat, search base, photos | This page |
| First release | People, WE CAN NOW, Activities | This page (Proposed as the whole first release) |
| Later | Communities, free Events, Places, then Opportunities | Not specified yet. Each gets its own requirements before work starts. |

**Not included:** live maps of people, exact distances, venue check-in, swiping, payments, paid tickets, video calls, fitness or health data, compatibility percentages, and a business portal.

### Three ideas that stay separate

| Idea | Time | Who | Example |
| --- | --- | --- | --- |
| NOW | Short, minutes to 2 hours | One person's availability | "Free for coffee now" |
| Activity | Planned date and time | A host and a small group | Four people play badminton on Saturday |
| Event (later) | Planned date and time | An organizer and registrants | A club meetup next month |

## 2. What Module 1 already provides

| Need | Already in place |
| --- | --- |
| Account and sign-in | WeCan accounts, access tokens and device sessions, checked on every request |
| Adults only | Sign-up refuses anyone under 18, and the birth date is private |
| Public name | Display name and username, with their change rules |
| Account states | Active, suspended, deactivated, pending deletion, deleted and banned |
| Abuse limits | Request limits shared by all servers |
| Consent history | Versioned documents and recorded decisions |

Everything else in this page is new.

## 3. Rules for every feature

1. **Eligible person.** Only an active account with a recorded birth date and an age of 18 or over, by the server's UTC date, can use Discovery or appear in it. Accounts from before registration that lack a birth date are refused.
2. **Hidden first.** Nobody appears to others until they turn their Discovery profile on. They can turn it off at any time, with immediate effect.
3. **Consent before contact.** Private messages open only after the other person accepts a connection request or a NOW invitation. Sending a request never opens a chat.
4. **Blocking wins** over every other rule, on every screen and route.
5. **No precise location.** No GPS is collected. People choose an area from a list. Coordinates, distances and "last seen" are never stored or returned.
6. **The server decides.** Age, visibility, capacity, expiry and permissions are checked when a list is read and again when an action is taken. Values from the app are never trusted for this.
7. **No silent disclosure.** A hidden, blocked, suspended or missing person gives the same 404 answer. Nobody is told that they were blocked.
8. **Account changes apply at once.** A deactivated, suspended, banned or pending-deletion account disappears from Discovery immediately. When a deletion completes, the person's Discovery data is removed too.

## 4. Discovery profile

| Field | Rule | Shown to others |
| --- | --- | --- |
| Display name and username | From the account, changed under the existing rules | Yes |
| Bio | Optional, up to 300 characters, any script. Proposed: links, email addresses and phone numbers are refused. | Yes |
| Interests | Proposed: 1 to 10 from a fixed list | Yes |
| Looking for | At least one intent from the list below | Yes |
| Area | Required. One city or municipality from a list, Nepal first (Proposed) | Yes, as a name only |
| Languages | Optional, up to 5 from a fixed list | Yes |
| Age | Off until the person allows it | Only when allowed, as a number of years |
| Photo | Optional (Proposed) | Yes, after screening |
| Birth date, full name, email, phone | Never editable here | Never |

**Intents:** friendship, socializing, activities, study, fitness, exploration and professional networking. Dating is not offered (Proposed). Choosing friendship never means that a person agreed to dating.

A profile can be turned on only when its required fields are filled. Removing a required field from a visible profile is refused, so the person turns the profile off first.

## 5. Block and report

**Block.** One tap, no reason asked. From that moment, in both directions:

- neither person finds or opens the other's profile, NOW session or activities;
- a pending request or invitation between them is cancelled, and an existing connection ends;
- their private chat closes for new messages;
- in a group chat both belong to, each stops seeing the other's new messages. Neither is removed from the activity, but a host can remove a member.

Unblocking restores nothing. The two people start again with a new request.

**Report.** A person can report a profile, a message, a NOW session or an activity, with a reason: harassment, impersonation, scam, unsafe activity, objectionable content or other, and an optional note of up to 1,000 characters. The reported person is not told. Reporting does not block automatically, but the answer lets the app offer it.

A report keeps a copy of the reported text, so evidence survives an edit or removal. Only authorized staff can read reports. **Staff review must exist before public launch**, although the full admin dashboard comes last (see step D10 in the design).

## 6. Connection requests

| Rule | Value |
| --- | --- |
| Intro message | Optional, up to 200 characters |
| Pending time | 14 days, then expired |
| Per pair | One pending request or one connection between two people, whoever sent it |
| Both ask each other | The second person is shown the request already waiting. It is never accepted silently. |
| Answers | The receiver accepts or declines. The sender can cancel. |
| After a decline | The sender gets no notification and can ask again after 30 days (Proposed) |
| Daily limit | 20 new requests per person per day (Proposed) |
| Remove a connection | Either person can, at any time. The chat becomes read-only (Proposed). |

## 7. Notifications

- Each person has a list of notifications in the app, with an unread count, for: request received, request accepted, NOW invitation received and accepted, activity join requested, accepted, declined, changed and cancelled, and new message.
- A notification refers to a record and never copies a message's text.
- A person's own actions, and anything from someone they blocked, create no notification.
- Read notifications are removed after 90 days (Proposed).
- Phone push notifications wait for the Flutter app. They will be opt-in and will show no private text on the lock screen.

## 8. Text chat

- Text only, up to 2,000 characters per message. No photos, voice, files or calls.
- A private chat has exactly two people. It opens from an accepted connection or an accepted NOW invitation, and a pair has only one private chat.
- A group chat belongs to one activity. Only accepted members can read or write.
- A message sent twice because of a weak network is stored once.
- A chat from a NOW invitation stays open after the session ends, until one person leaves or blocks the other (Proposed). It does not make the two people connected.
- A member who leaves or is removed cannot read new messages. The chat closes for new messages 7 days after the activity ends (Proposed).
- Messages arrive live while the app is open. After a lost connection, the app reads what it missed from the API.

## 9. People

- The list shows eligible, visible people who share at least one chosen intent. It can be filtered by intent, interests, area, age range and language.
- An age filter returns only people who show their age, so that a filter can never reveal a hidden age.
- The order is simple and explainable: shared interests 35%, shared intents 30%, area 20%, recently active 15%. The score is never shown.
- An empty result says so and offers a wider area. It never says how many people live in an area.
- Opening a profile checks everything again, so an old card in the app cannot open a hidden or blocked profile.

## 10. WE CAN NOW

| Rule | Value |
| --- | --- |
| Length | 30, 60, 90 or 120 minutes, starting now |
| Per person | One session at a time, even when two phones start one together |
| Contents | One to three intents, an optional category, an optional note of up to 140 characters, an area |
| Pause | Hides the session and stops new invitations. The end time does not move. Waiting invitations cannot be accepted until it resumes. |
| End | At any time, or by itself at the end time |
| Invitation | One per person per session, with an optional note of up to 200 characters |
| Accepting | Opens a private chat. Several invitations can be accepted. |

Nothing can be invited or accepted after the end time, even when the background cleanup is late. The app can offer "make this an activity", which fills in a form and creates nothing until the person confirms.

## 11. Activities

| Field | Rule |
| --- | --- |
| Title | Required, 3 to 80 characters |
| Description | Required, up to 1,000 characters |
| Category and area | Required, from lists |
| Meeting place | Optional public place as text. The app warns against private home addresses. |
| Start and end | Required, with a time zone. Starts in the future, within 90 days, and lasts up to 24 hours (Proposed). |
| Capacity | 2 to 50 people, the host included (Proposed) |
| Joining | Open, or the host approves |
| Visibility | Public, or invite-only and never listed |
| Cost | Optional text for information. The app takes no money. |

- **Activity states:** draft, published, completed, cancelled. A draft is visible only to its host.
- **Member states:** pending, accepted, declined, withdrawn, removed. The host counts as an accepted member.
- A pending request holds no seat. When two people are accepted for the last seat at once, exactly one gets it.
- Nobody can join after the start.
- A change of time, area or place notifies every member, who can leave without a reason.
- Capacity cannot go below the number of accepted members.
- A cancelled activity notifies its members, accepts no changes and leaves every list.
- When a host's account is suspended or deletion is requested, their future activities are cancelled. A deactivated host's future activities are cancelled too (Proposed).

## 12. Acceptance scenarios

| Scenario | Expected result |
| --- | --- |
| A suspended account, or one without a birth date, opens Discovery | 403, no data |
| A person never turned their profile on | They appear nowhere, and their profile link gives 404 |
| A person hides their profile while someone has their card open | The next open or request gives 404 |
| A blocks B, and B opens A's profile, sends a request or sends a message | Same answer as a person who does not exist. No hint of a block. |
| A and B send each other a request at the same moment | One pending request, accepted only by an explicit answer |
| A request is declined | No chat exists. No notification to the sender. |
| A request is 14 days old and the cleanup job is late | It can no longer be accepted |
| The same message is sent three times with one client id | One message |
| Someone asks for the live messages of a chat they are not in | Refused, and nothing is delivered |
| A chat member is blocked while both are online | New messages stop at once in both directions |
| Two phones start a NOW session at the same moment | One active session |
| A NOW session ended a second ago | It is not listed, and inviting or accepting is refused |
| Two people are approved for the last seat at once | One accepted, one told that the activity is full |
| An activity member is removed | They can no longer read or write in its chat |
| An account's deletion completes | Profile, connections, requests, NOW sessions and notifications are gone, and its messages show no author |
| A feature is switched off | Its routes give 404, and nothing from it appears elsewhere |

## 13. Open questions

Work on a step can start once the questions it depends on are answered. The proposed answer is used until then only for planning.

| # | Question | Proposed answer | Needed for | Who decides |
| --- | --- | --- | --- | --- |
| 1 | Is the area a city or municipality, or a district? | City or municipality, as in the guide's examples. Search can widen to the district. | D1 | Owner |
| 2 | Is dating included? | Not in the first release. It would also need gender and "who I want to meet", which the guide does not cover. | D1 | Client |
| 3 | Can a person ask again after a decline? | Yes, after 30 days | D3 | Owner |
| 4 | What happens to the chat when a connection is removed? | It becomes read-only | D4 | Owner |
| 5 | Can two people keep chatting after a NOW session ends? | Yes, until one leaves or blocks | D4 | Owner |
| 6 | Is a photo required to appear in People? | No | D6, D7 | Owner |
| 7 | Is the first release only People, NOW and Activities? | Yes | After D9 | Client |
| 8 | Who reviews reports, and how fast? | No proposal. A named person is needed. | Before launch | Client |
| 9 | How long are chats and reports kept? | Chats until both people have deleted their accounts. Reports for 12 months after they are closed. Needs a legal check. | D2, D4 | Owner, with legal advice |
| 10 | Which storage service holds photos? | Compare prices when D6 is planned | D6 | Owner |
