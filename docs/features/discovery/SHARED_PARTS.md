# Discovery D5 — feature switches and saved items

Step D5 adds what the seven Discovery features share: a switch for each feature, and one list of saved items. It completes [Phase 1](DISCOVERY_DESIGN.md#7-build-order). The paging planned for this step arrived earlier, with the [block list](SAFETY.md#lists-in-pages).

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| ListDiscoveryFeatures | `GET /api/v1/discovery/features` | 200 `{"features": ["people", "places"]}` |
| ListSavedItems | `GET /api/v1/saved?type=&cursor=&limit=` | 200 `{"items": [...], "nextCursor"}` |
| SaveItem | `PUT /api/v1/saved/{type}/{id}` | 204 |
| RemoveSavedItem | `DELETE /api/v1/saved/{type}/{id}` | 204, whether or not it was saved |

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it). They share its limit of 120 requests a minute.

## Feature switches

`people`, `now`, `activities`, `communities`, `events`, `places` and `opportunities` each have a switch in the table `feature_switches`. [`swiping`](SWIPING.md) has one too, and works only while `people` is on. **All eight are off until the owner decides to open them** (C2).

- While a feature is off, its routes answer 404 and no other feature shows its content. Only features that are on appear in `GET /discovery/features`, so the app shows no button that leads nowhere.
- The switch is read from the database and kept in memory for 15 seconds. A feature that has to be closed in a hurry is therefore closed on every server within 15 seconds, without a new release.
- When the switches cannot be read, the request fails. An outage never opens a feature.
- The role that serves people cannot change a switch. [Managers do it in the dashboard](FEATURE_SWITCHES.md), with a reason and a record. Until the dashboard website exists, a manager can use the route itself, and an operator can always do it as the database owner:

```sql
UPDATE wecan.feature_switches SET is_on = true, changed_at = now() WHERE feature = 6; -- places
```

The profile, blocks, reports and saved items have no switch, because every feature needs them.

## Saved items

A person saves an activity, community, event, place or opportunity to find it again. The list is private: the owner of a saved item is not told. People cannot be saved, because following someone who never agreed to a contact would work around the rules on requests.

| Member | Meaning |
| --- | --- |
| `type`, `id` | What was saved |
| `savedAt` | When. The last saved comes first. |
| `available` | False when the caller can no longer see it. Everything below is then null. |
| `title`, `areaName`, `startsAt`, `cover` | What a list row shows. The last three are null when the item has none. The cover is the approved one of an event or community, or the [photo of a place](PLACES.md#the-photo-of-a-place), as signed links of one hour. |
| `category` | Its category, in the form of its card |
| `host` | The host of an activity in the form of its card, otherwise null. The username and photo are there only while the host appears in People for the caller. |

- **One type alone.** `type` is `activity`, `community`, `event`, `place` or `opportunity` and lists only these, with pages of its own. Any other value gives 400 `invalid_input`. A type whose feature is switched off gives an empty list.
- **On the page of an item.** GetActivity, GetCommunity, GetEvent, GetPlace and GetOpportunity answer with `saved`, which is true when the caller saved the item. Nobody else is told, its owner included.
- **Checked on every read.** Only the type and identifier are stored, never a copy. The feature that owns the item is asked again each time, so an item that was cancelled, hidden, made private or belongs to someone who blocked the caller turns into "no longer available". No reason is given.
- **Only what the caller can see can be saved.** An unknown item, an unknown type and a hidden item give the same 404 `not_found`, so saving cannot be used to find out what exists.
- **Closed features.** Items of a feature that is switched off are left out, and return when it is on again.
- **Limit.** 500 items a person, a technical limit against misuse. Then 409 `saved_list_full`. It also holds for requests sent at once (tested).
- Saving twice and removing twice change nothing. An item that is gone can still be removed.

### Adding a type

The step that builds a feature implements `ISavableItems` for its own type: it returns the cards of the items the viewer may see now. [Notifications](CONNECTIONS.md#what-a-notification-shows) take the title of their subject from the same cards. The operation that opens one item asks `ISavedItems.HasAsync` for `saved`. [Activities](ACTIVITIES.md), [communities](COMMUNITIES.md), [events](EVENTS.md), [places](PLACES.md) and [opportunities](OPPORTUNITIES.md) do so.

## Data

Migration `024_discovery_shared.sql` adds `feature_switches` and `saved_items`. It only adds, so an older API version keeps working beside it.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Saved item: the account, type, identifier and time | Finding something again | The person who saved it | Removed, or the deletion of the account completes |
| Feature switch | Opening and closing features | Everyone, as a list of open features | Always |

The new role `wecan_discovery` in [tools/sql/discovery-role.sql](../../../tools/sql/discovery-role.sql), connected through ConnectionStrings__WeCanDiscovery, reads the switches and changes saved items. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts that it reaches nothing else, that no other role of the API reads what a person saved, and that every feature ships switched off.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 024, creates the role and adds ConnectionStrings__WeCanDiscovery to `.env` without changing other values. Then use the Postman collection's folder "13. Feature switches and saved items".

## Later

- Each feature step guards its routes with its switch, implements `ISavableItems` for its type and adds tests that a closed feature shows nothing.
- [The first screen and My Discovery](DISCOVERY_HOME.md) and the [search](SEARCH.md) are in the same feature folder.
