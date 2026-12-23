# Account 5C — change the display name and username

Step 5C lets a person change the two public names chosen at sign-up from the app's "Edit profile" screen: the display name at most once every 14 days, the username at most once every 30 days, with the old username held for 30 days so nobody can take it over at once. It follows the confirmed name rules in [REGISTRATION_REQUIREMENTS.md](../registration/REGISTRATION_REQUIREMENTS.md) section 3 and the acceptance scenarios in section 8, [decision 0003](../../decisions/0003-token-issuance.md) (note 14) for the new scope, and the coding standard's least-privilege roles.

## Operations

| Operation | Route | Scope | Answer |
| --- | --- | --- | --- |
| GetAccountNames | `GET /api/v1/account/names` | `profile:read` | 200 `{"displayName", "username", "displayNameChangeableAt", "usernameChangeableAt"}` |
| ChangeDisplayName | `PUT /api/v1/account/names/display-name` `{"displayName": "..."}` | `profile:edit` | 200 `{"displayName", "nextChangeAt"}` |
| ChangeUsername | `PUT /api/v1/account/names/username` `{"username": "..."}` | `profile:edit` | 200 `{"username", "nextChangeAt"}` |

A changeable-at or next-change time of `null` means the name may change now. The routes answer 404 while the token server is off. The account is always the token's own; a suspended, deactivated or pending-deletion account gets 403.

## Rules

| | Display name | Username |
| --- | --- | --- |
| Format | 1–50 visible characters in any script, emoji included; trimmed; no invisible or direction-changing characters. The same rules as sign-up. | 3–30 ASCII letters, digits, underscores and periods; no leading, trailing or double periods; reserved names (admin, support, wecan, official and others) refused. Stored in lowercase. |
| Uniqueness | Others may use the same name | One account per name, ignoring letter case |
| How often | Once every 14 days | Once every 30 days |
| Error answers | 400 `invalid_display_name`, 409 `change_too_soon` | 400 `invalid_username`, 409 `username_unavailable`, 409 `change_too_soon` |

- **When the wait starts.** At the last successful change, never at sign-up, so a new account may correct either name at once. `change_too_soon` carries `nextChangeAt`, which the app shows as a date.
- **No-op saves.** Sending the current display name, or the current username in any letter case (`Asha` for `asha`), succeeds and starts no wait, because the stored value does not change.
- **The full name.** Changing the display name never changes the private full name, and the full name is never shown in its place.

## The old username

When the username changes, the old one goes into `username_holds` for 30 days. During that time no sign-up and no other rename can take it, which stops someone from taking over a name that friends still search for. The person who gave it up cannot take it back sooner either, since their own wait is also 30 days; after that it is free for anyone, them included.

This hold is separate from the 90-day hold after a completed deletion ([ACCOUNT_DELETION.md](ACCOUNT_DELETION.md)): an account deleted after a rename holds its current username for 90 days, while the earlier name keeps its own 30-day hold.

## Concurrency

Each change locks the account and profile rows first, then rechecks that the account is active and the wait has passed. A rename then takes the per-username advisory locks of both the old and the new name, in alphabetical order. Account creation and the deletion hold take the same per-username lock, so two people asking for one free name at once get it once: one rename succeeds and the other gets `username_unavailable` (tested). The unique index on `normalized_username` remains the last line of defence.

## Data

Migration `019_name_changes.sql` adds `users.username_changed_at` and `user_profiles.display_name_changed_at`, both empty until the first change. No backfill is needed. Events, with neither name: `account.display_name_changed`, `account.username_changed`.

## Database role

The new role `wecan_account_names` in [tools/sql/account-names-role.sql](../../../tools/sql/account-names-role.sql), connected through ConnectionStrings__WeCanAccountNames, which the API requires while the token server is on. It reads only the status, usernames and display names, changes only the two names (and the legacy display name copy that migration 004's trigger keeps equal to the profile), adds or extends username holds, and records events. It cannot read password hashes, contacts, full names or birth dates, remove holds, or reach any other table. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this.

## Local testing

After pulling, run `bash tools/local-db.sh reset`: it applies migration 019, creates the role and adds ConnectionStrings__WeCanAccountNames to `.env` without changing other values. The Postman collection's folder "9. Change names" signs in with `profile:edit`, reads the names, and changes the display name and username.

## Later

- Moderation of offensive names and impersonation (requirements section 3), with the admin dashboard (see [ROADMAP.md](../../ROADMAP.md)).
- Showing the new names to other people, once public profiles exist.
