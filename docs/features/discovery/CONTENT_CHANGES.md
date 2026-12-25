# Changes of approved content

An event, a community or an opportunity that is public stays as staff approved it. A material change waits for staff beside it, also when they know the person (decision C47 of the [requirements](DISCOVERY_REQUIREMENTS.md)). It answers finding R2 of the [review](MODULE_2_REVIEW.md).

## What waits and what applies at once

| Kind | Waits for staff | Applies at once |
| --- | --- | --- |
| [Event](EVENTS.md) | Title, description, category, online link, another venue, another area | Start, end, time zone, seats, end of registration, visibility, community, another way of writing the same venue |
| [Community](COMMUNITIES.md) | Name, description, rules, category, scope, area, a visibility for more people | How people join, a visibility for fewer people |
| [Opportunity](OPPORTUNITIES.md) | Title, description, category, skills, arrangement, area | Deadline, community |
| [Cover](PHOTOS.md#covers) | Every new image, since the first version | Taking one away |

The text filters and the usual limits apply to every change, whether it waits or not. A draft changes as a whole, because nobody else sees it.

**A correction of a venue applies at once** when only capitals, spaces and punctuation differ, in any script: "Community Hall North Gate" may become "Community hall, north gate". Every letter, number and sign has to stay, in the same order. A letter or two can send people to another entrance, as in "North Gate" and "South Gate", "Gate A" and "Gate B", or "पूर्वी ढोका" and "पश्चिमी ढोका", and no list of words knows every name of a place. A corrected spelling therefore waits for staff as well. "Hall 1, 2" is not "Hall 12", and "Floor -1" is not "Floor 1". The new text is compared with the venue that staff approved or that was published. Everything else is another venue and waits, whether it is a place from the list or a free address. Staff see `place` when it is a listed one. An address without it was verified by nobody.

## For the person who changes something

- The app sends every field with `PUT`, as before. The answer is 200 `{"status", "changeWaits"}`.
- `GET` shows the approved version to everybody. The organizer, the owner and admins, or the publisher also get `change`, with the values that wait and `sentAt`. The app fills its form with them, so that saving another field does not drop the change.
- A new change replaces the waiting one. Sending the approved values again drops it.
- When staff refuse, the approved version stays public and `refusal` says why, until the next change.
- People can still register, join and apply while a change waits.

## For staff

- A change is in the [waiting list](REPORT_REVIEW.md#the-waiting-list) as a `content_check`, with the same 24 hours. GetContentCheck answers the new version in `content` and what others see now in `current`. For a new record `current` is null.
- Approving replaces the public version in one step. Refusing needs a message, which the person reads.
- Every sent version has its own identifier. When it was replaced or taken back in the meantime, the decision answers 404 and changes nothing, so staff never approve a text they did not read. When only something that applies at once changed, the identifier stays.
- Each decision stays in the [record of actions](STAFF_ACCOUNTS.md#record-of-actions). The copies of both versions are kept for 12 months.
- Reports, removal and closing concern the version that people see, and end a change that waits.

## When a change ends without a decision

| What happens | The change |
| --- | --- |
| The event starts | Is dropped, and the organizer gets `event_change_expired` |
| The event, community or listing closes, or the community becomes read-only | Is dropped |
| The admin who sent it loses the role or leaves | Is dropped |

## Notifications

| `type` | Told |
| --- | --- |
| `event_change_approved`, `event_change_refused` | The organizer |
| `community_change_approved`, `community_change_refused` | The owner or admin who sent it |
| `opportunity_change_approved`, `opportunity_change_refused` | The publisher |
| `event_change_expired` | The organizer |
| `event_changed` | Everyone registered, after an approved change and after a new time or corrected venue. They can give the seat back until the event is over. |
| `community_changed` | The members, who can leave at any time |
| `opportunity_changed` | Applicants who wait or were accepted. One who waits can withdraw. |

Only `event_changed` reaches the phone. The others stay in the app. A later one of the same kind replaces the earlier one.

## How it is kept safe

- Migration `047_checked_changes.sql` adds the waiting values and the approved copy to `content_checks`, and `checked_venue` to events.
- Triggers refuse a change of these columns while a record is public, unless the function that carries out a decision of staff makes it. The roles of the features cannot publish around the check (tested). The comparison of a venue's text is in the application, in `VenueCorrection`.
- The people who are told, the record and its check are always locked in this order, so a decision and a change of the same record take turns.
- A change that waits is deleted with the account of the person who sent it.
