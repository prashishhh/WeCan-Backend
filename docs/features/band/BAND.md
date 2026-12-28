# Fitness band: permission, connection and deletion

This is the first step of the fitness band. A person allows WeCan to work with their health data, allows the app to collect readings from a band, connects one band, and can delete everything about it at any time. No reading is saved yet: steps, heart rate, sleep and workouts follow in the next steps, on top of the rules here.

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

All need a WeCan token with the scope `band:use`, which is separate from the scopes of Discovery. They share a limit of 60 requests a minute for each account.

## Who may do what

| Caller | Read, give a permission, connect | Withdraw, disconnect, delete |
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

## Deleting

DeleteBandData removes everything about the band at once and withdraws both permissions. It cannot be undone. The deletion of an account does the same when it [completes](../users/ACCOUNT_DELETION.md#completing-the-deletion), 30 days after the request.

Both use one database function, `wecan.delete_band_data`. A later step that adds a table must name it `band_…` and add it to this function. `DeleteBandDataTests` compares every table with that name and fails when one is forgotten or left empty in the test.

## Data

Migration `054_bands.sql` adds `band_permissions`, `band_connections` and the function. It adds only, so an older API version keeps working beside it.

| Question | Answer |
| --- | --- |
| Purpose | Knowing what the person allowed, and which pairing may send readings |
| What is kept | Which document was accepted and when; the pairing, model, firmware version and time of the connection |
| What is not kept | The Bluetooth address, serial number or name of the band |
| Sensitivity | High. It shows that somebody shares health data. |
| Who reads it | The person. No staff, no other role, no log. |
| Until when | Until the person withdraws, disconnects or deletes, or their account is deleted. The consent history stays, as for the other documents. |

## Database role

The new role `wecan_band` in [tools/sql/band-role.sql](../../../tools/sql/band-role.sql) keeps the two tables and adds to the consent history. It learns whether an account may use a band only as a yes or no, and cannot read an account, contact, name, birth date or the consent history. No other role reads the band tables. The account deletion role may only run the function that deletes. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts all of this, also for tables that later steps add.

## Settings

| Setting | Meaning |
| --- | --- |
| `Band__Enabled` | False unless set. The routes answer 404 and the role is not needed. |
| `ConnectionStrings__WeCanBand` | Connection of the role `wecan_band`. Required when bands are on. |

Before bands are opened, an operator publishes one document of each type, `health_data` and `band_collection`, in `consent_documents`. Their texts need a legal check first, in English and Nepali.

## Tests

`GetBandTests`, `ChangeBandPermissionTests`, `ConnectBandTests`, `DisconnectBandTests` and `DeleteBandDataTests` cover the operations against PostgreSQL: the refusals, the switch, requests at the same time, newer documents and a completed account deletion. `BandOperationTests` and `BandRulesTests` cover the rules without a database. No real band has been used yet.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 054, creates the role and publishes placeholder documents. Set `Band__Enabled=true` in `.env`, start the API, and use the Postman folder "30. Fitness band".

## Rollout

Apply migration 054 and run `tools/apply-roles.sh` before the new API version starts, also while bands stay switched off: the deletion of an account already calls the new function.

## Rollback

Set `Band__Enabled` to false. The routes disappear with the next start, and the data stays. The previous API version can then run again, and the new tables stay unused. Its account deletion does not know the band tables, so delete the band data of all accounts first if the older version has to stay for longer than the 30 days of a deletion.
