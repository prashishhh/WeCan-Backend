# Fitness band

A person allows WeCan to work with their health data, allows the app to collect readings from a band, connects one band, and can delete everything about it at any time. The app copies steps and heart rate from the band, and shows them for each day. Sleep and workouts follow in the next step, on top of the rules here.

The first band is the HK50. The app talks to it over Bluetooth with the supplier's kit, and this backend never talks to a band. The owner approved the plan on 2026-12-28. It follows the two separate consents of [REGISTRATION_REQUIREMENTS.md](../registration/REGISTRATION_REQUIREMENTS.md), one for health data and one for wearable data collection.

**Bands are switched off.** Every route answers 404 until `Band__Enabled` is true, and the first public release goes out without them.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| GetBand | `GET /api/v1/band` | 200 with both permissions, the document for each, and the connected band or null |
| ChangeBandPermission | `PUT /api/v1/band/permissions/{type}` `{"given", "documentId"}` | 204 |
| ConnectBand | `PUT /api/v1/band/connection` `{"connectionId", "model", "firmwareVersion"}` | 204 |
| DisconnectBand | `DELETE /api/v1/band/connection` | 204, also when no band is connected |
| DeleteBandData | `DELETE /api/v1/band` | 204, also when there is nothing |
| SaveBandReadings | `POST /api/v1/band/readings` `{"connectionId", "steps", "heartRates"}` | 200 with `saved`, `ignored` and `lastSavedAt` |
| GetBandDay | `GET /api/v1/band/days/{date}?timeZone=` | 200 with the steps and heart rate of the day |

All need a WeCan token with the scope `band:use`, which is separate from the scopes of Discovery. They share a limit of 60 requests a minute for each account.

## Who may do what

| Caller | Read, give a permission, connect, save readings | Withdraw, disconnect, delete |
| --- | --- | --- |
| No or a wrong token | 401 | 401 |
| Token without `band:use` | 403 | 403 |
| Suspended, under 18 or without a birth date | 403 `discovery_not_available` | Yes |
| Active adult | Yes, their own | Yes, their own |

Taking health data back never depends on the state of the account, as long as the person is signed in. The caller always comes from the token, so nobody can reach the band of somebody else. Staff have no route or screen for it.

## Permissions

| Type | Allows |
| --- | --- |
| `health_data` | WeCan keeps and works with health data |
| `band_collection` | The app collects readings from the band |

- The app asks for each on its own, in the order of the answer, with nothing chosen beforehand.
- To give one, the app sends the `documentId` of the document that the person accepted. 409 `consent_outdated` means a newer one was published, so the app reads the band again and shows it. 503 `consent_unavailable` means that none is published.
- When a newer document is published, a given permission stays and shows `needsRenewal`. A band that is connected stays connected. A new connection needs the new document.
- Withdrawing either one disconnects the band in the same transaction. What was saved stays, and the app then offers to delete it.
- Each change is written to the consent history in the same transaction. Repeating a decision records nothing.

## Connecting

The app makes a new UUID for each pairing and sends it as `connectionId`. Repeating the request with it changes nothing twice, and updates the firmware version after an update of the band. The firmware version matters because the meaning of some readings depends on it.

| Problem | Answer |
| --- | --- |
| A permission is missing or needs renewal | 409 `permission_required` |
| Another pairing is connected | 409 `band_already_connected`. The app offers to disconnect it first. |
| A wrong value | 400 `invalid_input` with `field` |

A person has one band at a time. Requests of one person take turns, so two bands at once connect only one, and a band is never left connected without both permissions.

GetBand shows the `connectionId`. An app that was installed again, or a new phone, keeps using it for the same band. A new pairing would start again without the days the band still remembers.

## Saving readings

The band keeps about 7 days, so the app copies often and sends everything the band still has. That is safe at any time:

- Steps come in quarters of an hour with distance and kilocalories, and heart rate once a minute. The time of a reading is its key, so one that is sent again replaces the earlier one and is never added to it.
- A quarter only grows while it is running. A copy with fewer steps is an older one that arrived late, and changes nothing.
- A copy that arrives after the band was disconnected or a permission withdrawn is refused with 409 `band_not_connected`. So is one with the `connectionId` of another pairing.
- `lastSavedAt` says when readings last arrived, for "Last saved today" in the app. A copy in which nothing could be kept does not change it.

```json
{
  "connectionId": "6a4c1d5e-0f0b-4c57-9f0e-2f6a4f1f7a11",
  "steps": [{ "startsAt": "2026-12-28T06:15:00+05:45", "steps": 420, "distanceMeters": 300, "calories": 16 }],
  "heartRates": [{ "measuredAt": "2026-12-28T06:20:00+05:45", "beatsPerMinute": 92 }]
}
```

Every time needs an offset. Android gives calories as small calories, which the app divides by 1,000.

| Reading | What happens |
| --- | --- |
| Without a time, an offset or a value, or more than 2,500 of one kind | 400 `invalid_input` with `field`, and nothing is saved. It is a mistake of the app. |
| Heart rate outside 25 to 250, also the 0 of a band that is not worn | Left out |
| Steps outside 1 to 5,000, distance outside 0 to 15,000 metres or energy outside 0 to 1,000 kilocalories in a quarter | Left out |
| A quarter that does not start at :00, :15, :30 or :45 | Left out |
| From before the band was connected, older than 31 days, or more than 10 minutes in the future | Left out. The quarter in which the band was connected counts. |
| The same time twice in one request | Counts once |

What is left out is counted in `ignored` and does not stop the rest. Otherwise one impossible value would block copying until the band has overwritten its memory. The app does not send it again. These limits are first values, to be checked with the sample band.

## Showing a day

A day begins and ends at midnight in the `timeZone` that the app sends, such as `Asia/Kathmandu`, and has 23 or 25 hours where the clocks change. Times in the answer are in UTC.

- `steps` has the total, distance and kilocalories, and every quarter with steps.
- `heartRate` has the lowest, highest and average of the readings, and each of them. It is null when none was measured. The average is one of readings, not of time.
- A day without readings is an answer with 0 steps, not an error. Saved days stay visible after the band is disconnected.

## Deleting

DeleteBandData removes everything about the band at once and withdraws both permissions. It cannot be undone. The deletion of an account does the same when it [completes](../users/ACCOUNT_DELETION.md#completing-the-deletion), 30 days after the request.

Both use one database function, `wecan.delete_band_data`. A later step that adds a table must name it `band_…` and add it to this function. `DeleteBandDataTests` compares every table with that name and fails when one is forgotten or left empty in the test.

## Data

Migration `056_bands.sql` adds `band_permissions`, `band_connections` and the function. Migration `060_band_readings.sql` adds `band_steps`, `band_heart_rates` and `last_saved_at`, and extends the function. Both add only, so an older API version keeps working beside them.

| Question | Answer |
| --- | --- |
| Purpose | Knowing what the person allowed and which pairing may send readings, and showing the person their steps and heart rate |
| What is kept | Which document was accepted and when; the pairing, model, firmware version and time of the connection; steps, distance and kilocalories for each quarter of an hour; heart rate for each minute at most; when readings last arrived |
| What is not kept | The Bluetooth address, serial number or name of the band |
| Sensitivity | High. These are health data. |
| Who reads it | The person. No staff, no other role, no log. A refusal names the field and never a value. |
| Until when | The connection until it ends. Readings until the person deletes them or their account is deleted; their removal after 12 months follows in step 4, before bands are opened. The consent history stays, as for the other documents. |

## Database role

The new role `wecan_band` in [tools/sql/band-role.sql](../../../tools/sql/band-role.sql) keeps the band tables and adds to the consent history. It cannot move a reading to another person or delete single readings. It learns whether an account may use a band only as a yes or no, and cannot read an account, contact, name, birth date or the consent history. No other role reads the band tables. The account deletion role may only run the function that deletes. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts all of this, also for tables that later steps add.

## Settings

| Setting | Meaning |
| --- | --- |
| `Band__Enabled` | False unless set. The routes answer 404 and the role is not needed. |
| `ConnectionStrings__WeCanBand` | Connection of the role `wecan_band`. Required when bands are on. |

Before bands are opened, an operator publishes one document of each type, `health_data` and `band_collection`, in `consent_documents`. Their texts need a legal check first, in English and Nepali.

## Tests

`GetBandTests`, `ChangeBandPermissionTests`, `ConnectBandTests`, `DisconnectBandTests`, `DeleteBandDataTests`, `SaveBandReadingsTests` and `GetBandDayTests` cover the operations against PostgreSQL: the refusals, the switch, requests at the same time, newer documents, a completed account deletion, repeated and late copies, impossible values, a full week in one request and the day of Nepal. `BandOperationTests`, `BandRulesTests` and `BandReadingsTests` cover the rules without a database. No real band has been used yet.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migrations 056 and 060, creates the role and publishes placeholder documents. Set `Band__Enabled=true` in `.env`, start the API, and use the Postman folder "30. Fitness band".

## Rollout

Apply migrations 056 and 060 and run `tools/apply-roles.sh` before the new API version starts, also while bands stay switched off: the deletion of an account already calls the new function.

## Rollback

Set `Band__Enabled` to false. The routes disappear with the next start, and the data stays. The previous API version can then run again, and the new tables stay unused. Its account deletion does not know the band tables, so delete the band data of all accounts first if the older version has to stay for longer than the 30 days of a deletion.
