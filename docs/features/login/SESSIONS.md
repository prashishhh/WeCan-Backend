# Login 2C — device sessions

Step 2C gives every sign-in its own device session, as decided in [ADR 0003](../../decisions/0003-token-issuance.md). It builds on the [sign-in page](SIGN_IN.md) from step 2B. A person can be signed in on at most five devices; a session ends after 30 days without use or 90 days in total, whichever comes first. The API checks the session on every request since [step 2D](ACCOUNT_TOKENS.md), and the session list with sign-out and the new-device email were added in [step 2E](MANAGE_DEVICES.md).

## What a session is

A session is one row in `user_sessions` for one signed-in device. It is linked by identifier only to the OpenIddict authorization that holds that device's tokens; no token or hash is copied into it. The tokens carry the session's id as the `sid` claim.

| Rule | Value | Where it is enforced |
| --- | --- | --- |
| Devices per account | 5 live sessions | At sign-in, under a per-account database lock |
| Idle limit | 30 days since the last refresh | At every code redemption and refresh |
| Absolute limit | 90 days from sign-in, however often it is used | At every code redemption and refresh; the last refresh token is cut short to end on day 90 |
| Account state | Active only | At every code redemption and refresh |

A session counts as live while it is not signed out, is under 90 days old, was used in the last 30 days and its authorization is still valid. An idle or expired session therefore frees its slot without any clean-up running first.

## Sign-in with a sixth device

1. The password is right, but the account already has five live sessions. No code and no session are created.
2. The page lists the five devices by kind (iPhone, iPad, Android device, Mac, Windows computer, Other device), when each signed in and when each was last used, least recently used first. The kind comes from the browser's User-Agent and is only a hint, never a security decision.
3. The person picks one to sign out, or cancels. Cancelling sends the app `access_denied` and changes nothing.
4. Signing one out revokes that device's authorization and tokens at once, records `session.replaced`, and starts the new session in the same transaction, so the count never passes five.

The choice is a random 256-bit value kept in the page's hidden fields. Only its SHA-256 hash is stored, in `session_selections`. It belongs to one account, works once and lasts 5 minutes (the table refuses anything over 10). The password is not asked again within that time. A chosen session that is not one of the account's own live sessions is ignored and the page offers a fresh choice; another account's device can never be signed out this way. An expired or used choice shows the sign-in page again with "That choice expired or was already used."

## Refresh tokens

Every time the token endpoint is about to issue tokens, for a code or a refresh token, a handler looks up the session from `sid` and `sub`:

- The session was signed out or replaced, went unused for 30 days, reached 90 days, or its account is no longer active: the request fails with `invalid_grant` and the app must sign in again.
- Otherwise the session's last use is updated and the new refresh token lives 30 days or until day 90, whichever is sooner.

Refresh tokens still rotate on every use. The grace period for reusing the previous token is now set explicitly to 30 seconds: long enough to survive a refresh response lost on a mobile network, short enough that a stolen token used later ends the whole session, including the newest token.

## Confirming the person

Some changes need a sign-in from the last 10 minutes. The app can have the person confirmed on the session they already have instead, without a second one: see [SESSION_CONFIRMATION.md](SESSION_CONFIRMATION.md).

## Concurrency

Admission takes a transaction-scoped advisory lock per account (`wecan:session-admission:<account id>`), checks the account is active and its security stamp is the one read with the password (so a sign-in checked before a [password reset](PASSWORD_RESET.md#sign-ins-that-race-a-reset) cannot start a session after it), optionally signs out the chosen device, counts live sessions and inserts the new one. Two devices signing in at the same moment are therefore admitted one after the other; a test signs in six browsers at once against an account with three sessions and checks exactly two get in.

The authorization is created before the transaction, because OpenIddict uses its own connection. When admission is refused, that unused authorization is revoked straight away. A replaced device's tokens are revoked after the commit; if that step fails, its refresh still fails because the session row is already signed out.

## Data, roles and clean-up

Migration `012_device_sessions.sql` adds `authorization_id` and `device_label` to `user_sessions`, makes `device_key` optional until devices are bound to an app installation key (an ADR 0003 release blocker), and adds `session_selections`.

The `wecan_sessions` role from [sessions-role.sql](../../../tools/sql/sessions-role.sql) can read only account ids, statuses and security stamps (compared, never changed) and authorization ids and statuses, manage sessions and selections, and add security events. It cannot read passwords, email addresses or tokens, delete sessions, or change who a session belongs to or when it expires. `registration_checks.sql` verifies this on every test run.

An hourly job (when `RegistrationCleanup:Enabled` is on) deletes sessions that ended more than 30 days ago, expired choices and confirmations, and OpenIddict tokens and authorizations past their use. It runs as `wecan_cleanup`, which gains only the columns it needs.

Security events: `session.started`, `session.replaced` and `login.device_limit`, with only the type, time and account.

## Configuration and local testing

`ConnectionStrings:WeCanSessions` is required when the token server is on. `bash tools/local-db.sh reset` applies the migration, creates the role and adds the setting to `.env`. Then follow the browser test in [SIGN_IN.md](SIGN_IN.md#configuration-and-local-testing): signing in six times with the same account shows the device choice on the sixth.

## Rollback

Set `TokenServer:Enabled` to false. The migration only adds nullable columns, a table and indexes; the previous release ignores them.
