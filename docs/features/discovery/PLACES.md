# Discovery D13 — places to go

Step D13 fills Places with public places in all of Nepal and gives the team the tools to correct them. It follows section 10 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C19, C29, C31, C33 and C50. The data comes from OpenStreetMap, as [decision 0008](../../decisions/0008-openstreetmap-places.md) describes.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowsePlaces | `GET /api/v1/places?category=&area=&q=&cursor=&limit=` | 200 `{"items": [card], "nextCursor", "credit"}`, by name |
| ListPlaceCategories | `GET /api/v1/places/categories` | 200 `{"items"}` with English and Nepali names |
| GetPlace | `GET /api/v1/places/{placeId}` | 200 `{"card", "latitude", "longitude", "openingHours", "facilities", "checkedAt", "sourceUrl", "credit", "coverCredit", "saved"}` |

These need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. Nobody needs a finished setup to look around (C5). While Places is [switched off](SHARED_PARTS.md#feature-switches), every route answers 404. Lists have [pages](SAFETY.md#lists-in-pages).

| Operation for staff | Route | Answer |
| --- | --- | --- |
| ListStaffPlaces | `GET /api/v1/staff/places?name=&status=&area=&cursor=&limit=` | 200 `{"items", "nextCursor"}`, also places that people do not see |
| GetStaffPlace | `GET /api/v1/staff/places/{placeId}` | 200 the place with its corrections, open reports and cover |
| AddPlace | `POST /api/v1/staff/places` `{"content", "listed"}` | 201 `{"placeId"}` |
| CorrectPlace | `PUT /api/v1/staff/places/{placeId}` `{"content", "reportCount"}` | 204 |
| ListPlace | `POST /api/v1/staff/places/{placeId}/list` | 204 |
| HidePlace | `POST /api/v1/staff/places/{placeId}/hide` `{"reportCount", "reason"}` | 204 |
| CheckPlace | `POST /api/v1/staff/places/{placeId}/check` `{"reportCount"}` | 204 |

| SetPlaceCover | `PUT /api/v1/staff/places/{placeId}/cover`, a form with `file`, `origin`, `source`, `creditText`, `creditUrl`, `nobodyRecognisable` | 204 |
| RemovePlaceCover | `DELETE /api/v1/staff/places/{placeId}/cover` | 204, whether or not it had one |

These need a live [staff session](STAFF_ACCOUNTS.md) and work while Places is switched off, so the team can prepare the list before it opens.

## What a place shows

| Field | Rule |
| --- | --- |
| `name` | Up to 120 characters, as the source writes it |
| `category` | One of 12, see below |
| `address` | Up to 200 characters, or null when only the area is known |
| `area` | The city or municipality. It always follows from the position. |
| `latitude`, `longitude` | For directions, which the app opens in the phone's own map app |
| `openingHours` | Up to 255 characters in the notation of OpenStreetMap, such as `Mo-Fr 09:00-17:00`, or null |
| `facilities` | `outdoor_seating`, `toilets`, `wheelchair`, `wifi`. A missing one is unknown, not absent. |
| `source` | `openstreetmap`, or `wecan` for a place that the team added |
| `cover` | The [photo of the place](#the-photo-of-a-place) as `small`, `large` and `expiresAt`, or null. It is on the card, so also in the home list, the search and the saved items. |
| `checkedAt` | When a refresh last found it, or the team last looked at it |
| `credit` | The text and link that the licence asks for. The app shows it beside every list and page that has it. |
| `coverCredit` | The `text` and `url` to show with the photo on the page of the place, or null when it needs none |

There are no ratings or prices, because the source has none that may be used, and photos come from the team only. A place page never says who is there.

| Category | Taken from OpenStreetMap |
| --- | --- |
| `attraction` | Attractions, monuments, castles, archaeological sites |
| `cafe` | Cafés |
| `community-centre` | Community centres |
| `coworking` | Coworking spaces |
| `culture` | Museums, galleries, arts centres, theatres, cinemas |
| `fitness` | Fitness centres |
| `library` | Libraries |
| `park` | Parks and gardens |
| `restaurant` | Restaurants, fast food, food courts |
| `shopping` | Marketplaces and malls |
| `sports` | Sports centres, stadiums, pitches |
| `viewpoint` | Viewpoints |

Without a cover, the app shows an icon of the category on a plain colour. It never takes a picture from somewhere else.

Homes, schools, hospitals, hotels, bars and places of worship are left out, and so are private and disused places and every entry without a name. The owner can change the list of categories and this choice. Phone numbers, websites and the names of mappers are never taken over.

## The refresh

A background service asks every hour whether a refresh is due, which is once a week. Several servers may run it: the database gives the turn to one.

1. It downloads the extract for Nepal from `Places__SourceUrl` into a temporary file and reads all of it before anything changes.
2. It passes over entries with a [banned word](SAFETY.md#banned-words) and entries outside Nepal.
3. One transaction applies the result:

| The entry | What happens |
| --- | --- |
| Is new | It is listed |
| Changed | The new values are shown, with the team's corrections still on top |
| Changed in a corrected field | The correction stays, and staff [look at it](#the-work-of-the-team) |
| Now says the same as the correction | The correction is done and removed |
| Is gone | It leaves the list as `needs_checking`, and returns by itself when the source has it again |
| Was hidden by staff | It stays hidden |
| Has a cover | The cover stays, whatever else changes |

- An outage, a file that ends early or a broken file changes nothing, and it is tried again after 12 hours.
- A result without places, or with less than 70% of the known ones, is refused as a whole and logged as an error. It is more likely broken than true.
- Moving an entry in OpenStreetMap moves it to the right area here.
- Logs hold only the numbers of added, changed and missing places.

## States

```text
draft → listed                     the team added it
listed → needs_checking            OpenStreetMap does not have it any more
needs_checking → listed            it is there again, or staff list it
listed or needs_checking → hidden  staff hide it
hidden → listed                    staff list it again
```

Only a listed place is shown, saved and reported. Everything else answers 404 `not_found`. A place is never deleted, because saved items and plans refer to it.

## The work of the team

A place joins the [waiting list](REPORT_REVIEW.md#the-waiting-list) as `place`, with the place as `itemId` and no person, when

- somebody reported it,
- OpenStreetMap says something new in a field that the team corrected, or
- OpenStreetMap lost it while the team had corrected it, somebody saved it or a published plan takes place there. Other lost places only leave the list.

| Decision | What changes | Open reports |
| --- | --- | --- |
| Correct | What people see | Closed as `place_changed` |
| Hide, with a reason | Nobody sees it | Closed as `place_changed` |
| Check | Nothing: it is right as it is, and so is the correction | Closed as `no_action` |
| List | Everybody sees it | Stay open |

- A correction sends every value. Only what differs from OpenStreetMap is stored as one. Sending the values of OpenStreetMap takes the correction back.
- `corrections` shows for each field what people see, what the source says now and what it said when the team decided. `isNew` marks a difference that nobody looked at yet.
- Correct, hide and check send the `reportCount` that the screen showed. When more reports arrived since, the answer is 409 `case_changed` and nothing changes.
- A lost place cannot be left as it is: check answers 409 `place_needs_decision`. The team lists or hides it.
- Everybody on the team may decide about every place, because it belongs to nobody. Each decision is [on record](STAFF_ACCOUNTS.md#record-of-actions) with who made it.
- A wrong value answers 400 `invalid_input` with `field`: `name`, `category`, `address`, `position`, `openingHours`, `facilities`, `reportCount` or `reason`. `position` also stands for one outside Nepal.
- **The team enters only what it knows or checked itself.** Copying from Google Maps or another map or website is not allowed.

## The photo of a place

A place has one cover or none. Only the team adds, replaces and removes it, in any state of the place (C50). A person of the app cannot.

- The file rules are those of [other covers](PHOTOS.md#covers): JPEG, PNG or WebP, at most 10 MB, at least 400 pixels a side. It is stored anew in widths of 480 and 1440 pixels without its hidden data, such as where it was taken, and opens through signed links of one hour.
- It is shown at once while the place is listed. Nobody else checks it, because the team already looked at it.
- **Only a photo that the team took or has the right to use.** Never one from Google Maps, and none from another website without a licence or permission.
- **Nobody may be recognisable in it.** The one who sends it looks at it and confirms this with `nobodyRecognisable`. The server cannot see faces, so without the confirmation it refuses the photo.

| `origin` | Meaning | Credit |
| --- | --- | --- |
| `own_photo` | Somebody on the team took it | Optional |
| `permission` | Its owner allowed WeCan to use it | When the owner asks for one |
| `open_licence` | Its licence lets everybody use it, such as CC BY 4.0 | Always |

- `source` is required: who took or allowed the photo, or the page it comes from. Only the team sees it, in GetStaffPlace. It answers a question about the rights later.
- `creditText` and `creditUrl` come together or not at all. The text names who made the photo and the licence, and the link is an `https` address. The app shows both on the page of the place.
- A replaced or removed cover is gone from every answer at once, and its files are deleted within about an hour. A link that a phone already has works until it expires, at most one hour.
- While a place is hidden, a draft or lost, no answer to the app has its cover. The team keeps it, so it is back when the place is listed again. RemovePlaceCover deletes it for good.
- A report about a photo is a report about the place. Removing the photo leaves the report open, and the team then closes it with check, correct or hide.
- Each change is on record as `place_cover_set` or `place_cover_removed`.

| Code | Meaning |
| --- | --- |
| 400 `invalid_input` | `field` is `origin`, `source`, `creditText`, `creditUrl` or `nobodyRecognisable` |
| 400 `photo_not_readable`, 400 `photo_too_small`, 413 `photo_too_large` | The file breaks a rule |
| 404 `not_found` | There is no such place |
| 429 `rate_limited` | 100 uploads of one member of the team in 24 hours, with `Retry-After` |
| 503 `photos_unavailable` | The photo storage does not answer. Nothing changed. |

## Plans at a place

A host chooses a place for an [activity](ACTIVITIES.md) or an [event](EVENTS.md) with `placeId`.

- The place has to be listed and in the area of the plan. Otherwise the answer is 400 `invalid_input` with the field `placeId`.
- The plan keeps a text as well: what the host wrote, or the name and address of the place. This text stays when the place leaves the list, and then `placeId` is null in the answer.
- The page of a place asks for its coming plans with `GET /api/v1/activities?place=` and `GET /api/v1/events?place=`. Both have pages and the other filters, and an empty list or a 404 of a feature that is switched off simply shows nothing there.
- These lists hold public plans only. An activity whose meeting place only members see is never among them, not even for its members, and its answer names no `placeId` to others (C16). Plans for the members of a community or for invited people are left out.
- When staff hide a place, the hosts of its coming plans get `activity_place_hidden` or `event_place_hidden` and decide what to do. The plans go on. Members hear of it when the host changes the place.
- A draft whose place left the list cannot be published: 409 `place_not_listed`. The host chooses another one or writes the text alone.
- Hiding a place and saving or publishing a plan there take turns, so either the plan is refused or its host is told (tested with both at once).

## Reports and saved items

- The [report](SAFETY.md#reports) target `place` takes the reasons `incorrect_place_data`, `scam`, `unsafe_activity` and `objectionable_content`. It copies the name, address and opening hours. The reporter learns that it was reviewed.
- A place can be [saved](SHARED_PARTS.md#saved-items). The list shows its name, category, area and cover while it is listed.

## Data

Migration `037_area_shapes.sql` adds the outlines of the areas. Migration `038_places.sql` adds the tables below and widens reports, the waiting list and the record of staff. Migration `039_places_in_plans.sql` adds the place to activities and events, and two notifications. Migration `053_place_covers.sql` adds the covers and the two kinds of record. They change no existing data, and an older API version keeps working beside them.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Place: name, category, address, position, hours, facilities | The list | Everyone in Discovery | Always |
| Source entry: the same as OpenStreetMap says it | Comparing with the next refresh | Staff | Always |
| Correction: changed fields, who and when | Keeping the team's work | Staff, without who made it | It is taken back, or OpenStreetMap says the same |
| Cover: the stored photo, its origin, source and credit, who added it and when | Showing the place, and proving the right to do so | The photo and credit: everyone in Discovery. The rest: staff, without who added it | It is replaced or removed |
| Refresh: times and numbers | Knowing when the next one is due | Nobody | Always, one row a week |
| Outline of an area | Finding the area of a position | Nobody | Always |

None of this is about a person of the app. The source or credit of a photo can name who made it.

The new role `wecan_places` in [tools/sql/places-role.sql](../../../tools/sql/places-role.sql), connected through ConnectionStrings__WeCanPlaces, reads only listed places and applies a refresh through one function. It cannot change a place, read a correction or reach anything about a person beyond whether they may use Discovery. The API requires it while the token server is on. Staff decide on the role `wecan_moderation`, which cannot change what the source says and can only add or remove a cover as a whole. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts both.

## Handing out the data

The licence lets anybody ask for the entries of OpenStreetMap as WeCan publishes them, with the team's corrections. This query, run by an operator, gives exactly that part and nothing about people or staff:

```sql
\copy (SELECT e.external_id, p.name, p.category_code, p.address, p.area_code, p.latitude, p.longitude, p.opening_hours, p.facilities FROM wecan.places p JOIN wecan.place_source_entries e ON e.place_id = p.id WHERE p.state = 2 ORDER BY e.external_id) TO 'wecan-osm-places.csv' CSV HEADER
```

The file is given under the Open Database Licence with the credit "© OpenStreetMap contributors".

The app also names the source of the area outlines, "LocalBoundaries by Open Knowledge Nepal, CC BY 4.0", in its list of licences, as for the [area list](DISCOVERY_PROFILE.md#where-the-area-data-comes-from).

## Before launch

| To do | Who |
| --- | --- |
| Have the licence checked for this use | Owner, with a lawyer |
| Set `Places__SourceUrl` in production, for example to `https://download.geofabrik.de/asia/nepal-latest.osm.pbf` | Operator |
| Look at the first import: how many places each category and district has, and what is missing | The team |
| Fill the gaps in the main cities | The team |
| Add covers, beginning with the places on the first screen | The team, once the photo storage is [set up](PHOTOS.md#setting-up-cloudflare-r2) |

The import was tested with files that another program wrote, not with the real extract, because it could not be downloaded where this step was built.

## App review

- The app needs no location permission for Places. A person chooses an area.
- Every place can be reported, and staff hide it within 24 hours (Apple guideline 1.2).
- The credit is visible beside the data (guideline 5.2, use of other people's content).
- A photo is shown only with a recorded right to use it, and with its credit (guidelines 5.2.1 and 5.2.2). Apple may ask for the permission, and `source` says where to find it.
- No photo shows a recognisable person, so none is published without consent.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migrations 037 to 039 and 053, creates the role and adds ConnectionStrings__WeCanPlaces to `.env` without changing other values. Switch Places on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). Set `Places__SourceUrl` in `.env` to import the real places when the API starts, which downloads the whole extract, or leave it empty and add places as [staff](STAFF_ACCOUNTS.md#local-testing). Then use the Postman folder "24. Places".
