# Discovery — swiping

Swiping shows the people of [People](PEOPLE.md) one card at a time. A swipe to the right says "I would like to connect", and one to the left says "not now". Both stay private. When two people swipe right on each other, they are connected and their chat opens. This follows decision C49. It is for friendship and shared interests, not for dating (C9), and nobody has to use it: the list and the [connection request](CONNECTIONS.md#sending-a-request) stay as they are.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowsePeopleCards | `GET /api/v1/people/cards?intent=&interest=&area=&minAge=&maxAge=&language=&limit=` | 200 `{"items": [card]}` |
| ChoosePerson | `PUT /api/v1/people/{userId}/choice` `{"choice"}` with `connect` or `not_now` | 200 `{"state", "connectionId", "conversationId"}` |
| UndoPersonChoice | `DELETE /api/v1/people/{userId}/choice` | 204, whether or not there was a choice |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. All answer 404 while People or the switch `swiping` is [off](SHARED_PARTS.md#feature-switches). A new database has the switch off.

## Who may do what

| Caller | Cards | `not_now` | `connect` | Undo |
| --- | --- | --- | --- | --- |
| No or a wrong token | 401 | 401 | 401 | 401 |
| Token without `discovery:use`, or an account that is suspended, under 18 or without a birth date | 403 | 403 | 403 | 403 |
| Setup not finished | 409 `profile_incomplete` | Saved | 409 `profile_hidden` | Own choice |
| Hidden | Yes | Saved | 409 `profile_hidden` (C13) | Own choice |
| Appears in People | Yes | Saved | Saved, or connected | Own choice |

The caller always comes from the token. No field names whose choice it is, so nobody can choose, read or undo for somebody else.

## The cards

A card, the filters, the order and the refusals are those of [the list](PEOPLE.md#who-is-listed). These people are left out:

| Left out | Until |
| --- | --- |
| Somebody the caller swiped left | 30 days later |
| Somebody the caller swiped right | 90 days later |
| A connection, or a request that waits in either direction | It ends |
| Somebody whose request the caller declined | 30 days later |
| Somebody whose connection with the caller ended, for both of them | 30 days later |

- **There is no cursor.** A card leaves with the choice about it, so the next cards are always the first ones. The app asks again when few are left, and shows each `userId` once.
- **A decline is not told.** The person who was declined still finds the other one among the cards, as after a request that ran out.
- Reading cards counts towards the 60 pages an hour of the list.

## A choice

The checks run in this order, and the first one that fails gives the answer:

| Check | Refused with |
| --- | --- |
| People and swiping are on | 404 `not_found` |
| `choice` is one of the two codes, and the person is not the caller | 400 `invalid_input` |
| Fewer than 500 choices, and 50 times `connect`, in 24 hours | 429 `rate_limited` with `Retry-After` |
| Both accounts are active, and neither blocked the other | 404 `not_found` |
| The two are not connected yet | 409 `already_connected` with `connectionId` |
| For `connect`: no request between them waits | 409 `request_already_waiting` with `requestId` and `direction` |
| For `connect`: the caller appears in People | 409 `profile_hidden` |
| The other person appears in People | 404 `not_found` |

- **`saved` says nothing about the other person.** The answer is the same whether they swiped left, right or not at all.
- **`connected`** comes only when both want it. The other person's wish still has to count, and both have to appear in People at that moment.
- **Choosing again** replaces the choice and starts its time anew.
- **A wish ends after 90 days**, so nobody is connected through something they chose long ago.
- **An answer to a request settles older wishes.** After a decline, a swipe of the sender cannot connect the two against it.
- **A match is not a request.** It does not count towards the 20 requests a day.

## Privacy and misuse

| Risk | What stands against it |
| --- | --- |
| Learning who swiped left or right | No route, count or notification tells of a single choice. There is no list of "who likes you". Only the database role `wecan_connections` can read it. |
| Swiping right on everybody to see who answers | 50 a day. A choice that is undone still counts. |
| Copying all profiles through the cards | 60 pages an hour and 500 choices a day |
| Finding out that somebody blocked, hid or was suspended | One 404 for all of them, for both choices |
| Two swipes at once, or a swipe beside a block | All of them lock the pair of people first. There is one connection at most, and a block always wins. |
| Rating people | No score, no ranking and no number of matches exists |

## Notifications

`connection_matched` tells the person who chose first. Its subject is the connection. The one who swiped second reads it in the answer. On the phone it belongs to the group `answers`, and its text names nobody. See [phone alerts](PHONE_ALERTS.md).

## Data

Migration `052_people_choices.sql` adds the table `people_choices`, the switch, the notification and the mark `is_match` of a connection. It also lets a block remove the choices of the two people. It adds only, so an older API version keeps working beside it.

| Question | Answer |
| --- | --- |
| Purpose | Not showing a card again, and finding out that both want to connect |
| What is kept | Who chose, about whom, which of the two, and until when |
| Sensitivity | High. It tells what somebody thinks of another person. |
| Who reads it | The API through `wecan_connections`. The role `wecan_people` learns only that a choice exists. Staff, logs and reports never see it. |
| Until when | 30 or 90 days. Sooner after undo, a block, a match, an answered request, or the deletion of either account. |

[registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts the roles.

The privacy policy has to name these choices, their purpose and their time.

## App review

Read on 2026-12-27. These points lower the risk, and the decision stays with the stores.

| Rule | Here |
| --- | --- |
| [Apple 1.2](https://developer.apple.com/app-store/review/guidelines/): no objectification of real people, such as "hot-or-not" voting | No votes, scores or numbers. A card leads with shared interests and goals. |
| Apple 1.2: no random or anonymous chat | A chat opens only after both agree, between people with a name and a photo that staff checked |
| Apple 1.2: filter, report, block, published contact | As in [Safety](SAFETY.md#app-review). A card is reported and its person blocked with its `userId`. |
| Apple 4.3(b): new dating apps need a meaningfully different experience | WeCan is not a dating app (C9), and cards are one way among several to find people for something to do together |
| [Google Play](https://support.google.com/googleplay/android-developer/answer/14747720?hl=en): published child safety standards, a report inside the app and a named contact | On the [launch list](MODULE_2_LAUNCH_READINESS.md#7-legal-privacy-and-stores) already |

**What the app has to do:**

- Say "Connect" and "Not now". No hearts, "like", "hot", "match" percentages or dating words, also not in the store texts and screenshots.
- Offer both choices as buttons too, for people who cannot swipe or use a screen reader.
- Put "Report" and "Block" on every card.
- Keep the list one tap away, and never require swiping (client's guide, sections 1.1 and People).
- Show interests and goals on the card, and never a count of people who swiped.

## Tests

`BrowsePeopleCardsTests`, `ChoosePersonTests` and `UndoPersonChoiceTests` cover the operations against PostgreSQL: the refusals, both switches, two swipes at once, the times, blocks, hiding, requests, the daily limit and that nothing leaks. `PersonChoiceHandlerTests` and `PersonChoiceRulesTests` cover the rules without a database. `DeletionTraceTests` searches the whole database for a deleted person.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 052 and the grants. Switch People and swiping on:

```sql
UPDATE wecan.feature_switches SET is_on = true, changed_at = now() WHERE feature IN (1, 8);
```

Then use the Postman folder "29. Swiping" with a second visible person.

## Rollback

Close `swiping` first. The cards disappear within 15 seconds, and connections and chats stay. Then the previous API version can run again; the new table and columns stay unused. That version does not know the notification `connection_matched`, so remove these rows from `outbox_events` and `notifications` before it starts.

## Suggested, to be confirmed by the owner

- 30 days for "not now", 90 days for a wish, 50 times `connect` and 500 choices a day.
