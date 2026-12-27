# Login 3D — forgot password

Step 3D lets a person who forgot their password set a new one with a code sent to the email address or phone number they sign in with. It works for email accounts (code by email) and phone accounts (code on WhatsApp, see [WHATSAPP.md](../registration/WHATSAPP.md)). The routes exist only while the token server is on, because a password is only used through the [sign-in page](SIGN_IN.md).

## Operations

All three are anonymous, answer `no-store`, reject unknown JSON fields and are limited to 60 requests per network address per hour on each server.

| Operation | Route | Body | Answer |
| --- | --- | --- | --- |
| StartPasswordReset | `POST /api/v1/password-reset/start` | `login`: the email address or international phone number | 202 with `resetId`, `maskedDestination`, `deliveryChannel` (`email` or `whatsapp`), `nextStep` `verifyOtp`, `otpExpiresInSeconds` (600) and `resendAvailableInSeconds` (60) |
| VerifyPasswordResetOtp | `POST /api/v1/password-reset/verify-otp` | `resetId`, `otp` (six digits) | 200 with `resetToken`, `tokenExpiresAt` and `nextStep` `setPassword` |
| CompletePasswordReset | `POST /api/v1/password-reset/complete` | `resetToken`, `password` | 200 with `status` `passwordChanged` and `nextStep` `signIn` |

Errors use the [Problem Details codes](../../ERRORS.md):

| Case | Answer |
| --- | --- |
| Malformed body, login, code or reset id | 400 |
| Wrong, used, ended or expired code, or an unknown reset id | 400 `invalid_or_expired_code` |
| Unknown, used or expired reset token | 400 `invalid_or_expired_reset_token`: start again |
| New password refused | 400 `password_too_short`, `password_too_long` or `password_blocked`; the token keeps working |
| Too many requests | 429 with `Retry-After` |
| A phone number while WhatsApp is not configured | 503 `delivery_unavailable` |
| Token server off | 404 |

## Reaching it

The app opens the reset from its own screens, or when the sign-in page sends the browser back with `password_reset=requested` after the person tapped "Forgot password?" there ([SIGN_IN.md](SIGN_IN.md#forgot-password)). That redirect carries the typed email address or phone number as `login_hint`, which the app can fill in as `login`. After the new password is set, the app opens a new sign-in request.

## The flow

1. **Start.** The login is read with the sign-in rule: text with `@` is an email address, anything else an international phone number. The server looks for an account whose confirmed contact matches. The answer is the same whether or not one exists or uses the other kind of contact. Every account that is not deleted gets a code, sent to the contact exactly as the account stores it. A suspended or banned person proves with it who they are on the [account page](../users/ACCOUNT_PAGE.md), and still cannot sign in to the app. A new password never cancels a deletion: the person then signs in and chooses "Keep my account" ([ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md)), and never reactivates a deactivated one, which needs "Reactivate my account" ([ACCOUNT_DEACTIVATION.md](../users/ACCOUNT_DEACTIVATION.md)). The same role also adds a first password to a signed-in Google or Apple account from the app ([ADD_PASSWORD.md](ADD_PASSWORD.md)).
2. **Code.** Six digits, valid for 10 minutes, with 5 wrong guesses allowed. A new start ends the earlier code. Only a keyed verifier (HMAC with Registration:VerificationKey) is stored, never the code, and the code is never logged.
3. **Reset token.** A correct code ends at once and gives a random 32-byte token that works once, for 10 minutes. Only its keyed verifier is stored. A new token ends any earlier one for the account.
4. **New password.** It follows the sign-up rules: 15 to 128 characters and not on the blocklist. In one transaction the password hash and the security stamp change, the token and any open codes end, and every device session of the account is revoked. After the commit the sessions' OpenIddict authorizations and tokens are revoked too. If that step failed, the devices would still be refused by the per-request session check.
5. **Follow-up.** The sign-in attempt counts for the account's email address and phone number are cleared, so the person can sign in straight away. A confirmed email address is told "Your WeCan password was changed" with the time in UTC. These steps run after the commit, never undo the change and are not retried.

No session is issued. The person signs in with the new password on the sign-in page.

## Why no answer reveals an account

- The start answer, status, limits and database work are the same for a known and an unknown contact. Delivery runs in the background (a bounded in-memory outbox of 1,000 codes, four sends at a time), so the response time does not depend on the email or WhatsApp provider either. If the outbox is full the code is dropped; the answer is unchanged and the person asks again after the wait.
- The masked destination is made from what the person typed, not from the account.
- Every verify failure is the same `invalid_or_expired_code`; every token failure is `invalid_or_expired_reset_token`.

## Limits

| Limit | Value | Where |
| --- | --- | --- |
| Codes per email address or phone number | 1 a minute, 5 an hour, 10 a day | Shared with sign-up codes through `verification_sends`, so mixing the flows sends no more messages |
| Code requests per network address | 10 an hour | Shared across servers (`password-reset-send-address`) |
| Code checks per network address | 30 an hour | Shared across servers (`password-reset-verify-address`) |
| Wrong guesses per code | 5 | In the database |
| All three routes per network address | 60 an hour | Each server |
| WhatsApp messages | The daily budget in WhatsApp__DailyMessageLimit | Counted like sign-up codes |

Counts for contacts without an account are kept too, so the limits cannot be used to find accounts.

## Sign-ins that race a reset

A sign-in checks the password and then starts the session, and with five devices already signed in the person first picks one to sign out, within 5 minutes. Without a check, a sign-in with the old password could pass the password check just before a reset and start its session just after, keeping an attacker in. To close this:

- The sign-in reads the account's security stamp together with the password hash, and the device choice stores it with the single-use selection.
- The session starts only if the stamp is unchanged, checked under the same per-account advisory lock that the reset takes before it changes the password and revokes the sessions.
- A changed stamp gives the ordinary wrong-password page and records a `login.failed` event.

## Data

Migration `014_password_reset.sql`:

- `wecan.password_reset_tokens`: `id`, `user_id` (deleted with the account), `token_verifier` (unique, 32 bytes), `issued_at`, `expires_at` (at most 10 minutes after issue) and `revoked_at`. At most one active token per account. The hourly session cleanup deletes tokens an hour after they expire.
- `wecan.session_selections.credential_stamp`: the stamp read with the password, see above.
- Reset codes are rows in `wecan.verification_challenges` with purpose 2 (recovery) and the account's `user_id`, like sign-up codes.

Security events, with no address, code or token: `password.reset_requested`, `password.reset_code_rejected`, `password.reset_verified`, `password.reset` and `password.changed_notified`.

## Database role

The new role `wecan_password_reset` in [tools/sql/password-reset-role.sql](../../../tools/sql/password-reset-role.sql), connected through ConnectionStrings__WeCanPasswordReset, which the API requires while the token server is on. It can find an account by its confirmed contact, count sends and store codes, change only `password_hash`, `security_stamp` and `concurrency_stamp`, end reset tokens, codes and device sessions, and add events. It cannot read the password hash, profiles or any other column, or create or delete accounts.

Existing roles need these grants when an existing database is upgraded (the scripts in `tools/sql` already hold them for new databases):

```sql
GRANT SELECT (id, status, security_stamp) ON wecan.users TO wecan_sessions;
GRANT SELECT (credential_stamp), INSERT (credential_stamp) ON wecan.session_selections TO wecan_sessions;
GRANT SELECT (security_stamp) ON wecan.users TO wecan_signin;
GRANT SELECT (id, expires_at), DELETE ON wecan.password_reset_tokens TO wecan_cleanup;
```

## Configuration and local testing

After pulling, run `bash tools/local-db.sh reset`: it applies the migration, creates the role and adds ConnectionStrings__WeCanPasswordReset to `.env` without changing other values. Then `bash tools/run-local.sh`. With Resend configured the code arrives by email; the Postman collection has a "Forgot password" folder that runs the three steps.

```
curl -X POST http://127.0.0.1:5080/api/v1/password-reset/start -H "Content-Type: application/json" -d '{"login":"you@example.com"}'
curl -X POST http://127.0.0.1:5080/api/v1/password-reset/verify-otp -H "Content-Type: application/json" -d '{"resetId":"<resetId>","otp":"<code>"}'
curl -X POST http://127.0.0.1:5080/api/v1/password-reset/complete -H "Content-Type: application/json" -d '{"resetToken":"<resetToken>","password":"<new password, 15 or more characters>"}'
```
