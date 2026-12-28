# Discovery D6 — photos and the staff photo check

A person adds up to four photos to their profile, and staff look at each one before anybody else sees it. This step follows sections 4 and 14 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C6, C7, C34, C35 and C38. [Decision 0007](../../decisions/0007-photo-storage.md) covers Cloudflare R2 and the image library.

With it, people can appear to others for the first time: setup needs an approved photo that shows the person's own face.

## Operations

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| ListProfilePhotos | `GET /api/v1/discovery/profile/photos` | The person (`discovery:use`) | 200 `{"photos"}` |
| AddProfilePhoto | `POST /api/v1/discovery/profile/photos`, a form with `file` and optional `replaces` | The person | 200 `{"photos"}` |
| OrderProfilePhotos | `PUT /api/v1/discovery/profile/photos/order` `{"photoIds"}` | The person | 200 `{"photos"}` |
| RemoveProfilePhoto | `DELETE /api/v1/discovery/profile/photos/{photoId}` | The person | 200 `{"photos"}` |
| GetPhotoCheck | `GET /api/v1/staff/photos/{photoId}` | Staff | 200 the photo and the person's others |
| ApprovePhoto | `POST /api/v1/staff/photos/{photoId}/approval` `{"showsFace"}` | Staff | 204 |
| RefusePhoto | `POST /api/v1/staff/photos/{photoId}/refusal` `{"refusal"}` | Staff | 204 |
| RemovePhoto | `POST /api/v1/staff/photos/{photoId}/removal` `{"rule", "reason", "caseId"}` | Staff | 204 |
| OpenStoredPhoto | `GET /api/v1/media/{storageKey}/{size}` | Anyone with a signed address, in development only | 200 the picture |

Every route of the person answers with all their photos as they are afterwards, so the app never has to work out what a change did to the others.

## The life of a photo

| State | Seen by others | How it continues |
| --- | --- | --- |
| `waiting` | No | Staff approve or refuse it, within 24 hours (C22) |
| `approved` | Yes | It stays until its person or staff take it away |
| `refused` | No | The person sees why for 30 days, then it is deleted |

- **The main photo** is the first approved one that shows the person's own face. Others see it first. The app marks it with `isMain`.
- **Order.** The app sends every photo that has a place. The first approved one must show the face, or the answer is 409 `first_photo_needs_face`.
- **Replacing.** `replaces` names a photo whose place the new one takes. An approved photo stays visible until the new one is approved, so nobody disappears from People while they wait.
- **Losing the last face.** When no approved photo with a face is left, the database hides the profile in the same transaction, whoever took the photo away. The person adds another one and shows the profile again. Showing the profile and removing the photo at the same moment cannot leave a visible profile without a face (tested).

## What happens to an upload

1. The cheap checks come first: the account, a free place, and at most 10 uploads in 24 hours.
2. The content decides whether it is a JPEG, PNG or WebP. The name and type that the phone sends are ignored.
3. The size of the picture is read before its pixels, so a small file that claims a huge picture is refused without using memory.
4. The picture is turned upright and drawn anew in two sizes, 480 and 1440 pixels on the longest side. **Its location, camera details and every other note are gone**, and so is anything hidden in the file. The original is never stored.
5. Both files go to a private storage under a random key that says nothing about the person.

| Limit | Value |
| --- | --- |
| Photos of a profile | 4 (C35) |
| File | 10 MB |
| Shortest side | 400 pixels |
| Picture | 50 million pixels, 25 million for a PNG |

An iPhone keeps its photos as HEIC, which few systems outside Apple can read. The app sends a JPEG instead; the usual photo pickers do this by themselves.

## Opening a photo

Photos have no public address. The API gives an address that is signed for one file and works for one hour, and only to somebody who may see the photo at that moment. The app shows it as it is, never stores it, and reads the list again for a new one. In production the picture comes straight from Cloudflare.

An address that was given out still works until its hour ends, also after a block. The next list no longer holds it.

## The check by staff

A waiting photo joins the [waiting list](REPORT_REVIEW.md#the-waiting-list) as `photo`. A photo of somebody who is suspended, deactivated or leaving waits until the person is back.

GetPhotoCheck shows the photo beside the person's others, to compare the face. Staff then decide:

| Decision | Meaning |
| --- | --- |
| Approve, `showsFace: true` | It shows the person's own face and can come first |
| Approve, `showsFace: false` | It is fine, for example taken from behind on a trek, but cannot be the main photo |
| Refuse, `not_yourself` | A cartoon, a pet, or only another person |
| Refuse, `unclear` | Too dark, blurred, or the person cannot be made out |
| Refuse, `objectionable` | Naked, violent, hateful or otherwise against the rules |
| Refuse, `contact_details` | A phone number, an address or a code to scan |

- The person gets `photo_approved` or `photo_refused` in the app and reads the reason beside the photo.
- Two decisions at the same moment count once (tested). The other answers 404 `not_found`.
- A photo without a face cannot replace the only one with a face: 409 `main_photo_needs_face`. Refuse it instead.
- Who may decide about whom is the same as for [reports](REPORT_REVIEW.md#who-may-decide-about-whom). Every decision joins the record of staff actions.
- The check sits behind the interface `IPhotoChecks`. An automatic check can make the same decisions later, with staff for the doubtful ones, without a change to the app (C7).

## Reports

- A report about a profile now names the photos that were shown. The new `targetType` `photo` reports a single one.
- Staff open the reported photos with the case, also when the person took them away in the meantime.
- RemoveReportedContent on a photo case, or RemovePhoto on any approved photo, takes it away and tells the person the broken rule. RemovePhoto with a `caseId` closes that case, for example when one photo of a reported profile is the problem.

## Covers

An event and a community can each have one cover image. It is optional.

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| SetEventCover, RemoveEventCover | `PUT` and `DELETE /api/v1/events/{eventId}/cover` | The organizer | 204 |
| SetCommunityCover, RemoveCommunityCover | `PUT` and `DELETE /api/v1/communities/{communityId}/cover` | The owner and admins | 204 |

- An upload is treated like a profile photo: the same file rules, the same two sizes, and one shared limit of 10 uploads in 24 hours.
- **A new cover waits for staff**, also on a draft. The approved one stays visible until then. Another upload replaces the one that waits or was refused.
- Staff find covers in the waiting list among the photos. GetPhotoCheck says so with `purpose` `event_cover` or `community_cover`, and `cover` names the event or community. `showsFace` means nothing for a cover, so the dashboard sends false. `not_yourself` cannot be a reason to refuse one.
- The person who added it gets `event_cover_approved`, `event_cover_refused`, `community_cover_approved` or `community_cover_refused`. The reason is beside the picture, in `newCover` of the event or community.
- A cover is never a profile photo. It does not count toward the four, and cannot make a profile visible.
- When an event or community is over, the approved cover stays with it and a waiting one is dropped: 409 `event_closed` or `community_closed` for a change. Removal by staff takes every cover away.
- A cover belongs to the account that added it. When that account is deleted, the cover goes too, and the community goes on without one.
- A cover is reported with its event or community, not on its own. The report keeps the picture that was shown (`coverId`), like the photos of a profile. RemovePhoto with the `caseId` takes only the cover away and closes the case.

The photo of a [place](PLACES.md#the-photo-of-a-place) follows the same file rules, but only the team adds it. It is shown without a second check, is kept in a table of its own and counts towards a limit of 100 uploads for each member of the team in 24 hours.

## Errors

| Status and `code` | When |
| --- | --- |
| 400 `photo_not_readable` | Not a whole JPEG, PNG or WebP |
| 400 `photo_too_small` | A side has fewer than 400 pixels |
| 413 `photo_too_large` | More than 10 MB, or too many pixels |
| 400 `invalid_input` | The order does not name each photo once. Load the photos again. |
| 404 `not_found` | Not one of the caller's photos, or an event or community that the caller may not see |
| 403 `role_required` | The cover of a community, by a member who is no admin |
| 409 `event_closed`, `community_closed` | The cover of something that is over |
| 409 `limit_reached` | Four photos already |
| 409 `first_photo_needs_face` | The new order would put a photo without a face first |
| 429 `rate_limited` | 10 uploads in 24 hours, with `Retry-After` |
| 503 `photos_unavailable` | The storage is not set up or does not answer |

A request that is far above the limit is cut off by the web server and answers 400. The app makes a photo smaller before sending it.

## Data

Migration `029_photos.sql` adds two tables and extends the reports, the waiting list, the notifications and the record of staff actions. Migration `036_covers.sql` lets a picture belong to an event or a community, and changes no existing one.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Approved photo | Showing the person | People who may see the profile, staff | The person or staff take it away, or the account is deleted |
| Waiting photo | The check | Its person and staff | It is decided |
| Refused photo | Telling the person what was wrong | Its person | 30 days |
| Cover | Showing an event or community | Who may see that event or community, staff | It is replaced or removed, or the account that added it is deleted |
| Photo in a report | Judging the report | Staff | The copy of the report is deleted, 12 months after the case is closed (C33) |

A deleted row always leaves a note in `media_removals`, written by a trigger. An hourly job deletes the files and tries again until the storage confirms it. An upload is noted there before its files are stored, so one that breaks off leaves nothing behind.

Completing an account deletion removes every photo. One that a report shows stays for staff until the copy of the report is deleted, so nobody takes evidence away by leaving (C27). Logs never contain a key or an address of a photo.

## Database role

The new role `wecan_photos` in [tools/sql/photos-role.sql](../../../tools/sql/photos-role.sql), connected through ConnectionStrings__WeCanPhotos, which the API requires while the token server is on. It adds, orders and removes photos. It cannot approve one, and reaches no account, profile, event, community or report. A function in the database tells it whether somebody may change a cover. Approving belongs to `wecan_moderation`, which cannot add a photo. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts both.

## App review

This completes what [Safety](SAFETY.md#app-review) lists for Apple's guideline 1.2: no picture reaches another person before somebody looked at it, each one can be reported on its own, and its person can be blocked.

The app asks for the photo library only when the person adds a photo, and says what it is for. The App Store's privacy details name photos as user content linked to the person.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 029, creates the role and adds ConnectionStrings__WeCanPhotos and PhotoStorage__Folder to `.env` without changing other values. Photos are then kept in `.local/photos` on this computer, and no Cloudflare account is needed.

Run the Postman folder "16. Staff accounts" up to "Sign in" first. The folder "18. Photos" then adds a photo, approves it as staff and opens it. Choose a picture of yours in "Add a photo".

## Setting up Cloudflare R2

1. Create a bucket. Leave public access and the `r2.dev` address off.
2. Create an R2 API token with "Object Read & Write" for this bucket only.
3. Set `R2__AccountId`, `R2__Bucket`, `R2__AccessKeyId` and `R2__SecretAccessKey` in the server's secrets, and leave `PhotoStorage__Folder` empty. The API refuses a folder outside development.

## Where others see them

[People](PEOPLE.md) shows the main photo on a card and all approved ones on the profile. The lists of requests, connections and open chats show the main one. So do activities, communities and other groups, and [notifications](CONNECTIONS.md#what-a-notification-shows), while the person appears in People for the viewer.

## Later

- An automatic check, when the number of photos asks for it.
