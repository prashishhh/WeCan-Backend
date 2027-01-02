# Account 5A — delete an account

Step 5A lets a person delete their WeCan account from the app, as App Store review guideline 5.1.1(v) and Google Play's account deletion policy require. The deletion is scheduled for 30 days later, so a person who changes their mind, or whose phone was taken, can keep the account. After that the account's personal data is removed for good. It follows [decision 0003](../../decisions/0003-token-issuance.md) (note 12) and the coding standard's rules for recent authentication and least-privilege roles.

## Operations

| Operation | Route | Who calls it | Answer |
| --- | --- | --- | --- |
| RequestAccountDeletion | `POST /api/v1/account/deletion` | The app, scope `account:delete` | 202 `{"deletesAt": "...", "appleAccess": "revoked" \| "not_revoked" \| null}` |
| SignIn (existing) | `POST /connect/authorize` with a correct password, or a Google or Apple sign-in, for an account pending deletion | The sign-in page | The page "This account will be deleted", with the date |
| SignIn (existing) | `POST /connect/authorize` with `deletion` and `action=keep-account` | The sign-in page | The deletion is cancelled and the device signed in, as after any sign-in |

People without the app, and suspended, banned or deactivated people, ask for the same deletion on the [account page](ACCOUNT_PAGE.md#deletion).

The route answers 404 while the token server is off. The app must ask for `account:delete` in its authorization request to use it; a token without it gets 403.

## Asking for deletion

`POST /api/v1/account/deletion`, with no body, from a device that signed in or was confirmed within the last 10 minutes. Otherwise the answer is 403 `recent_sign_in_required` and the app [confirms who the person is](../login/SESSION_CONFIRMATION.md) first. A stolen access or refresh token of an older session cannot delete an account. An account that is not active (suspended, banned, already pending) gets 403.

In one transaction, under the account's session admission lock:

1. The account's status becomes PendingDeletion (4), with `deletion_requested_at` and `deletion_due_at` 30 days later.
2. Every device session is ended, this one included, with its OpenIddict authorization, so no access or refresh token works any more.
3. Live password reset passes are ended.
4. The [Discovery profile](../discovery/DISCOVERY_PROFILE.md#appearing-and-hiding), if there is one, is hidden. It stays hidden after "Keep my account" until the person turns it on again.
5. The event `account.deletion_requested` is recorded.

Then, without ever undoing the request:

- Apple: when an Apple ID is linked, WeCan's access is revoked with Apple (see below). `appleAccess` is `revoked`, `not_revoked` (the app shows how to stop using Sign in with Apple in Settings > Apple ID > Sign-In & Security > Sign in with Apple), or `null` when no Apple ID is linked.
- The account's email, if it has one, gets a notice with the date and how to keep the account.

## Keeping the account

During the 30 days the account cannot be used, and signing in alone never cancels the deletion. After a correct password, or a Google or Apple sign-in linked to the account, the sign-in page shows "This account will be deleted on <date>" with two buttons:

- **Keep my account** cancels the deletion and signs the device in as usual (five-device choice and new-device email included). The account returns to Active, the event `account.deletion_cancelled` is recorded, and the email gets a notice.
- **Continue with deletion** returns to the app with `access_denied`, and nothing changes.

A person who forgot the password can reset it during the 30 days ([PASSWORD_RESET.md](../login/PASSWORD_RESET.md)); the reset does not cancel the deletion, and the next sign-in shows the choice.

The choice is a random, single-use value valid 5 minutes, stored only as its SHA-256 hash with the account's credential stamp. It is refused when it is used, expired, made up, or the password changed since it was made. A wrong password says nothing about the deletion.

## Completing the deletion

A background job runs every 15 minutes and completes up to 100 due deletions per pass, each in its own transaction under the account's admission and sign-in-method locks, after checking again that the account is still pending and due. For each account it:

- removes the profile, the Discovery profile with every chosen value, [photos and covers](../discovery/PHOTOS.md) with their files, blocks in both directions, saved items, connection requests and connections, [WE CAN NOW](../discovery/NOW.md#data) sessions and invitations, hosted [activities](../discovery/ACTIVITIES.md#data) and their part in those of others, organized [events](../discovery/EVENTS.md#data) and registrations, [opportunities](../discovery/OPPORTUNITIES.md#data) with their applications and those the person sent, drafts of [communities](../discovery/COMMUNITIES.md#data) and their place in every community, what they sent to staff for a check, notifications by and about the person, their [phones and alert settings](../discovery/PHONE_ALERTS.md#data), everything about their [fitness band](../band/BAND.md#deleting), notices from staff, the text and author of their chat messages and of their posts and replies in communities, their chat memberships and every chat whose other member is gone too, claims, provider links (and their stored Apple tokens), Identity tokens, codes, device choices, reset passes, deletion choices, visits of the account page and appeals;
- clears the username, email, phone number, password hash, display name and outside issuer from the account row, sets status Deleted (5) and `deleted_at`, and changes the security stamp;
- holds the username for 90 days in `username_holds`, so nobody can take it over at once;
- records `account.deleted` and emails a final notice to the address the account had.

The row itself stays, without anything that names the person, because security events and consent records refer to it. A deleted row cannot be changed again (trigger `keep_deleted_account`). The email address and phone number are free for a new sign-up at once; a Google or Apple identity starts a new sign-up.

## Apple

Apple asks apps that use Sign in with Apple to revoke the person's tokens when the account is deleted ([TN3194](https://developer.apple.com/documentation/technotes/tn3194-handling-account-deletions-and-revoking-tokens-for-sign-in-with-apple)). Revocation needs a refresh or access token, so:

- At each Apple sign-in the server keeps Apple's refresh token, encrypted with AES-256-GCM under a key derived from Registration:VerificationKey (HKDF-SHA256, its own label) and bound to the Apple subject. It is keyed by the Apple subject, so a new person's token waits for their sign-up. The external sign-in role can write tokens but never read them back; only the account deletion role reads them.
- At the deletion request the server revokes the token at Apple with its ES256 client assertion, then deletes it. If Apple cannot be reached, or no token was kept, the deletion goes ahead and the app shows the manual steps.
- Cleanup removes tokens of Apple IDs that never became linked to an account, 25 hours after they were kept.

## Apple's notifications

Apple requires every Services ID to register a server-to-server notification endpoint, and calls it when a person stops using Sign in with Apple for WeCan or deletes their Apple ID. The endpoint is `POST /api/v1/apple/notifications` (operation `ReceiveAppleNotification`), an anonymous route rate limited to 600 requests per client address per hour, which answers 404 while Apple sign-in is off.

Apple posts `{"payload": "<token>"}`. The token is accepted only when it is signed with RS256 by one of the keys Apple publishes (the same keys the OpenIddict client fetches for sign-in), issued by `https://appleid.apple.com`, addressed to the Services ID or to `Apple__AppBundleId` when set, and issued within the last day and not in the future. Anything else gets 400 and changes nothing; the reason is logged without the token or the Apple identifier. The event may come as an object or as a string holding one; both are read.

| Event | What changes |
| --- | --- |
| `consent-revoked` | Apple's stored token is removed and every device of the linked account is signed out. The link stays, so signing in with Apple again asks for consent again. |
| `account-delete` (also `account-deleted`, as seen in deliveries) | Apple's stored token is removed and every device signed out. When the account has a password or another provider, the Apple link is removed and the account's email gets the "sign-in method removed" notice. When Apple was its only way in, an active account's deletion is scheduled in 30 days, as if its holder had asked, and the account's email gets a notice that explains why; its holder can still keep it by resetting the password through its address and choosing "Keep my account". |
| `email-enabled`, `email-disabled`, any other type | Nothing. Mail to a relay address that no longer forwards is simply not delivered. |

Every valid notification gets 200, also when no account is linked to the Apple ID. Apple may repeat or drop notifications, so every change is safe to repeat. Each takes the account's admission and sign-in methods locks and checks the link again under them. Events: `account.apple_consent_revoked`, `account.apple_id_deleted`, and `account.deletion_requested` when a deletion is scheduled. The account deletion role applies them, with one new grant: EXECUTE on `wecan.user_has_password(uuid)`, to know whether a password remains without reading the hash.

## Data

Migration `017_account_deletion.sql`:

- `users`: `deletion_requested_at`, `deletion_due_at`, `deleted_at`, with checks that a pending account has both dates 30 days apart, and that a deleted account holds no username, address, number, password, name or outside identity.
- `deletion_cancellations`: hashed single-use choices, at most 5 minutes.
- `apple_refresh_tokens`: Apple subject, ciphertext, time.

Events, with no address or identifier: `account.deletion_requested`, `account.deletion_cancelled`, `account.deleted`, `account.apple_access_revoked`, `account.deletion_notified`.

## Database role

The new role `wecan_account_deletion` in [tools/sql/account-deletion-role.sql](../../../tools/sql/account-deletion-role.sql), connected through ConnectionStrings__WeCanAccountDeletion, which the API requires while the token server is on. It reads only the status, address, username, stamp and deletion dates of accounts, never a password hash, profile, consent or event; it may clear personal columns, end sessions and delete the account's own records. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this, and that only this role reads stored Apple tokens.

Existing databases need these grants after migration 017 (the scripts in `tools/sql` already hold them for new databases), and the role script itself:

```sql
GRANT SELECT (provider_key), INSERT (provider_key, token_ciphertext, updated_at), UPDATE (token_ciphertext, updated_at)
    ON wecan.apple_refresh_tokens TO wecan_external_signin;
GRANT SELECT (id, expires_at), DELETE ON wecan.deletion_cancellations TO wecan_cleanup;
GRANT SELECT (provider_key, updated_at), DELETE ON wecan.apple_refresh_tokens TO wecan_cleanup;
GRANT SELECT (login_provider, provider_key) ON wecan.user_logins TO wecan_cleanup;
GRANT EXECUTE ON FUNCTION wecan.user_has_password(uuid) TO wecan_account_deletion;
```

## Local testing

After pulling, run `bash tools/local-db.sh reset`: it applies migration 017, creates the role and adds ConnectionStrings__WeCanAccountDeletion to `.env` without changing other values. The Postman collection's folder "7. Delete account" signs in with `account:delete` and asks for deletion; signing in again shows the choice.

## Later

- After a permanent ban, keyed codes of the verified contacts can be kept for two years, once the owner switched that on: [RETURN_AFTER_BAN.md](../discovery/RETURN_AFTER_BAN.md). The privacy policy has to say so first.
- Deactivate and reactivate is [ACCOUNT_DEACTIVATION.md](ACCOUNT_DEACTIVATION.md) (5B). [Suspensions and bans](../discovery/REPORT_REVIEW.md#actions-on-accounts) stay in force when the person comes back. The person can appeal, or delete the account, on the [account page](ACCOUNT_PAGE.md).
