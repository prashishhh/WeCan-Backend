# Discovery corrections, step 7 — switches for managers

Managers open and close each of the seven features, and [swiping](SWIPING.md), in the dashboard, with a reason and a record. This follows decision C46 and closes finding R13 of the [review](MODULE_2_REVIEW.md). What a closed feature means for people is described in [shared parts](SHARED_PARTS.md#feature-switches).

## Operations

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| ListFeatureSwitches | `GET /api/v1/staff/features` | Managers | 200 `{"items": [switch]}`, all eight in a fixed order |
| SetFeatureSwitch | `PUT /api/v1/staff/features/{feature}` `{"isOn", "confirm", "reason"}` | Managers | 200 with the switch |

A **switch** holds `feature`, `isOn`, `changedAt`, `changedBy` and `reason`. The last two are null when the last change was made on the server, or when nobody has changed the switch yet.

## Rules

- **It reaches everybody at once,** so four things have to be right: a manager, an authenticator code from the last 10 minutes, a reason, and the code of the feature typed again in `confirm`. The dashboard should ask the manager to type it and must not fill it in.
- **Fast.** Every server follows within 15 seconds, for opening and for closing.
- **Nothing is lost.** Closing hides a feature and deletes nothing. When it opens again, everything is back, except what has ended by itself meanwhile.
- **On record.** `feature_opened` and `feature_closed` in the [record of staff actions](REPORT_REVIEW.md) name the feature, the manager, the time and the reason. The database refuses a change without a reason, and nobody can alter the record.
- **Two managers at once.** The first change counts. The second manager gets 409 `already_set` and looks again.
- **A closed staff account changes nothing more.** The database checks the manager again inside the change.

## Emergency

When the dashboard or its sign-in does not work, an operator with access to the database closes one feature or all of them as the owner of the database:

```sql
UPDATE wecan.feature_switches SET is_on = false, changed_at = now() WHERE is_on;
```

This leaves no record of staff actions, so the operator writes down who asked for it and why. The list then shows the change without a name.

## Errors

| Status and `code` | When |
| --- | --- |
| 400 `invalid_input` with `field` | `confirm` is not the code of the feature, or the reason is missing or too long |
| 403 `forbidden`, `confirmation_required` | Not a manager; the last code is older than 10 minutes |
| 404 `not_found` | There is no such feature |
| 409 `already_set` | The switch is in that position already |

## Data and roles

Migration `050_manager_switches.sql` adds the feature to the record of staff actions, and the answer about a member's own account described in [staff accounts](STAFF_ACCOUNTS.md#joining-the-team). It only adds.

The role `wecan_moderation` may read the switches and change `is_on` and `changed_at`. It cannot add or delete one. The role that serves people, `wecan_discovery`, still only reads them.

## Tests

`ListFeatureSwitchesTests` and `SetFeatureSwitchTests` cover both operations, the refusals, the 15 seconds, the record, a change on the server and two managers at once.

## Rollback

Return to the previous API version, and use the emergency statement for the switches. The new columns stay unused.
