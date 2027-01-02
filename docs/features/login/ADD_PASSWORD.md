# Account 5D — add a password to a Google or Apple account

Step 5D lets a person who signed up with Google or Apple add a password from the app's "Sign-in methods" screen. The account can then also sign in with its email address (or phone number) and the password, and can remove Google or Apple, which [PROVIDER_LINKING.md](PROVIDER_LINKING.md) refuses while the provider is the only way in. It follows [decision 0003](../../decisions/0003-token-issuance.md) (note 15), the password rules of [decision 0002](../../decisions/0002-identity-storage.md) and the coding standard's rules for recent authentication and least-privilege roles.

## Operation

| Operation | Route | Who calls it | Answer |
| --- | --- | --- | --- |
| AddPassword | `POST /api/v1/account/sign-in-methods/password` `{"password": "..."}` | The app, scope `sign-in-methods:manage` | 204 |

The route answers 404 while the token server is off. It uses the same scope as listing and removing sign-in methods, because it is the same screen.

## Rules

| Check, in this order | Answer when it fails |
| --- | --- |
| A WeCan access token with `sign-in-methods:manage`, for an active account | 401, or 403 |
| The device signed in or was confirmed within the last 10 minutes, as for removing a provider | 403 `recent_sign_in_required` (the app [confirms who the person is](SESSION_CONFIRMATION.md) first) |
| The account has a confirmed email address or phone number to type at sign-in | 409 `sign_in_contact_required` |
| The account has no password yet | 409 `password_already_set` |
| The sign-up password rules: 15–128 characters, not on the blocked list | 400 `password_too_short`, `password_too_long` or `password_blocked` |

- **Changing an existing password is not this operation.** A password is changed with Forgot password ([PASSWORD_RESET.md](PASSWORD_RESET.md)), which proves the contact with a code and signs every device out. Forgot password also works for a Google account with a confirmed address, so this step is the in-app shortcut for a signed-in person, not the only way.
- **Nobody is signed out.** Adding a password changes how the account can sign in next time, not who is signed in now; this follows removing a provider link. A new security stamp marks the credential change, so a sign-in choice made before it (such as the five-device choice) is no longer accepted.
- **Notice.** The account's email gets "A password was added to your WeCan account", with the time and what to do if it was not them. A failed send never undoes the change.
- **An Apple account without an email address** (Apple lets a person share none) has nothing to type at sign-in, so a password is refused with `sign_in_contact_required`.

## Concurrency

The password is checked and hashed before the transaction. The transaction then locks the account row and rechecks, under that lock, the account's status, the calling session, the contact and that no password exists. Two requests at once add one password; the other gets `password_already_set` (tested).

## Data and database role

No migration. Events, with no address: `password.added` and `password.added_notified`.

The change runs on `wecan_password_reset` ([tools/sql/password-reset-role.sql](../../../tools/sql/password-reset-role.sql)), the one role that writes password hashes; it still cannot read them, and learns whether one exists only from `wecan.user_has_password`. No new connection string is needed. Existing databases need these grants (the scripts in `tools/sql` already hold them):

```sql
GRANT SELECT (id, created_at, expires_at) ON wecan.user_sessions TO wecan_password_reset;
GRANT EXECUTE ON FUNCTION wecan.user_has_password(uuid) TO wecan_password_reset;
```

[registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts the role may call the function and still cannot read hashes.

## Local testing

No database reset is needed beyond the grants above (`bash tools/local-db.sh reset` applies them). With Google set up, sign up with "Continue with Google", then use the Postman collection's folder "10. Add a password": step 1 prints a sign-in link that asks for `sign-in-methods:manage`; after Google, copy the `code` from the address the browser stops at into `authorizationCode`, then run steps 2 to 4.
