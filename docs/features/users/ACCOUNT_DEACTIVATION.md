# Account 5B — deactivate and reactivate an account

Step 5B lets a person take a break from WeCan without losing anything: the account is deactivated from the app, every device is signed out, and nothing is deleted. Signing in again offers to reactivate it. It is the "Deactivated" state of [REGISTRATION_REQUIREMENTS.md](../registration/REGISTRATION_REQUIREMENTS.md) section 7 ("user temporarily disables the account"), and follows [decision 0003](../../decisions/0003-token-issuance.md) (note 13) and the same rules as [account deletion](ACCOUNT_DELETION.md): recent sign-in, explicit choice, least-privilege role.

## Operations

| Operation | Route | Who calls it | Answer |
| --- | --- | --- | --- |
| DeactivateAccount | `POST /api/v1/account/deactivation` | The app, scope `account:deactivate` | 204 |
| SignIn (existing) | `POST /connect/authorize` with a correct password, or a Google or Apple sign-in, for a deactivated account | The sign-in page | The page "This account is deactivated" |
| SignIn (existing) | `POST /connect/authorize` with `reactivation` and `action=reactivate` | The sign-in page | The account is active again and the device signed in, as after any sign-in |

The route answers 404 while the token server is off. The app must ask for `account:deactivate` in its authorization request; a token without it, including one with `account:delete`, gets 403. The scope is separate from deletion so the app asks for exactly what the screen does.

## Deactivating

`POST /api/v1/account/deactivation`, with no body, from a device that signed in or was confirmed within the last 10 minutes. Otherwise the answer is 403 `recent_sign_in_required` and the app [confirms who the person is](../login/SESSION_CONFIRMATION.md) first. Only an active account can deactivate itself: a suspended or banned account gets 403, so deactivation can never be used to step around a restriction, and an account pending deletion is already hidden.

In one transaction, under the account's session admission lock:

1. The account's status becomes Deactivated (3), with `deactivated_at`.
2. Every device session is ended, this one included, with its OpenIddict authorization, so no access or refresh token works any more.
3. Live password reset passes are ended.
4. The [Discovery profile](../discovery/DISCOVERY_PROFILE.md#appearing-and-hiding), if there is one, is hidden. Its answers stay, and it stays hidden after reactivation until the person turns it on again.
5. The event `account.deactivated` is recorded.

Then the account's email, if it has one, gets a notice that says nothing was deleted and how to come back (`account.deactivation_notified` when it was sent). A failed notice never undoes the deactivation.

What stays: the username, email address, phone number, password, profile, consents and linked Google or Apple IDs. Nobody else can register with the address, number or username while the account is deactivated. There is no time limit; a deactivated account is never deleted on its own.

## Reactivating

Signing in alone never reactivates. After a correct password, or a Google or Apple sign-in linked to the account, the sign-in page shows "This account is deactivated" with two buttons:

- **Reactivate my account** makes the account Active again and signs the device in as usual (five-device choice and new-device email included). The event `account.reactivated` is recorded and the email gets a notice, so a person whose password was taken learns of it.
- **Not now** returns to the app with `access_denied`, and nothing changes.

A wrong password says nothing about the account's state. A person who forgot the password can reset it while deactivated ([PASSWORD_RESET.md](../login/PASSWORD_RESET.md)); the reset does not reactivate, and the next sign-in shows the choice.

The choice is a random, single-use value valid 5 minutes, stored only as its SHA-256 hash with the account's credential stamp. It is refused when it is used, expired, made up, or the password changed since it was made. Cleanup removes it an hour after it expires ([CLEANUP.md](../registration/CLEANUP.md)).

## Deletion and Apple

- A deactivated account can be deleted: reactivate, then ask for deletion as usual.
- When Apple reports that the Apple ID of a deactivated account was deleted and the account has no other way in, its deletion is scheduled exactly as for an active account, and the deactivation ends ([ACCOUNT_DELETION.md](ACCOUNT_DELETION.md#apples-notifications)). With a password or another provider, only the Apple link is removed and the account stays deactivated.

## Data

Migration `018_account_deactivation.sql`:

- `users.deactivated_at`, with the check `users_deactivation`: an account is Deactivated exactly when the time is set.
- `reactivation_choices`: hashed single-use choices, at most 5 minutes, removed with the account.

Events, with no address or identifier: `account.deactivated`, `account.reactivated`, `account.deactivation_notified`.

## Database role

Deactivation runs on `wecan_account_deletion` ([tools/sql/account-deletion-role.sql](../../../tools/sql/account-deletion-role.sql)), the role for every change of an account's state by its holder, so no new connection string is needed. Existing databases need these grants after migration 018 (the scripts in `tools/sql` already hold them):

```sql
GRANT UPDATE (deactivated_at) ON wecan.users TO wecan_account_deletion;
GRANT SELECT (id, user_id, token_hash, credential_stamp, expires_at, used_at),
      INSERT (id, user_id, token_hash, credential_stamp, created_at, expires_at),
      UPDATE (used_at), DELETE
    ON wecan.reactivation_choices TO wecan_account_deletion;
GRANT SELECT (id, expires_at), DELETE ON wecan.reactivation_choices TO wecan_cleanup;
```

[registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts that no other app role reaches the choices.

## Local testing

After pulling, run `bash tools/local-db.sh reset`: it applies migration 018. The Postman collection's folder "8. Deactivate account" signs in with `account:deactivate`, deactivates, signs in again to see the choice and reactivates.

## Later

- Hiding a deactivated account's profile from other people, once profiles are visible to others.
- [Suspensions and bans](../discovery/REPORT_REVIEW.md#actions-on-accounts) stay in force when the person comes back. The person can appeal, or delete the account, on the [account page](ACCOUNT_PAGE.md).
