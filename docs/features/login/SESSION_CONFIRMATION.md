# Confirm who is using a signed-in device

Deleting the account, deactivating it, removing Google or Apple, and adding a password need a sign-in from the last 10 minutes. Signing in again for that would start a second [device session](SESSIONS.md) for the same phone, use one of the five device places and send the [new-device email](MANAGE_DEVICES.md#new-device-email). This step lets the person prove who they are on the sign-in page for the session they already have. It follows [decision 0003](../../decisions/0003-token-issuance.md) (note 17): the app never handles the password, and accounts with only Google or Apple can do it too.

## How the app uses it

1. One of the four changes answers 403 `recent_sign_in_required`.
2. The app calls `POST /api/v1/sessions/current/confirmation` and gets `confirmation`, which works once and for 5 minutes.
3. The app opens the system browser at `/connect/authorize` with the same parameters as for a [sign-in](SIGN_IN.md#how-the-app-signs-in), a new `state` and a new PKCE challenge, and adds `session_confirmation` with that value. `provider=google` or `provider=apple` skips the page, and `login_hint` fills in the address.
4. The page "Confirm it's you" takes the password, Google or Apple. The browser returns to the app's return address with `confirmation_code` and `state`.
5. The app checks `state` and sends the code with its PKCE verifier to `POST /api/v1/sessions/current/confirmation/complete`. The answer holds `confirmedUntil`, 10 minutes later.
6. The app repeats the change. Until `confirmedUntil` it does not have to ask again.

Signing in again is still accepted, so older app versions keep working.

| Operation | Route | Answer |
| --- | --- | --- |
| StartSessionConfirmation | `POST /api/v1/sessions/current/confirmation`, no body | 200 `{"confirmation", "expiresAt"}` |
| CompleteSessionConfirmation | `POST /api/v1/sessions/current/confirmation/complete` `{"confirmationCode", "codeVerifier"}` | 200 `{"confirmedUntil"}`; 400 `confirmation_code_invalid` |
| GetSignInPage, SignIn (existing) | `/connect/authorize` with `session_confirmation` | 302 to the app, as below; 200 with the page; 429 when limited; 400 when the page expired |

Both new routes need the scope `sessions:manage`, which the device list already uses, and answer 401 without a token, 403 without the scope or for an inactive account, and 404 while the token server is off. Together they allow 20 requests a minute per account (429).

| The browser returns with | When |
| --- | --- |
| `confirmation_code`, `state` | The person is the holder of the account |
| `error=access_denied`, `state` | The person tapped Cancel |
| `error=invalid_request`, `state` | The confirmation is unknown, used, replaced or expired, or the session or password changed. The app starts again at step 2 |

Closing the browser window returns nothing, as at sign-in.

## Rules

- **No sign-in.** A request with `session_confirmation` never issues an authorization code and never starts a session or a sign-up, whatever its value. It links no provider.
- **The same account only.** The password, or the linked Google or Apple identity, must belong to the account of the session. Another account changes nothing: the page says so without naming anybody, and the person can try again until the confirmation expires.
- **The same limits.** Passwords are checked through the same gate as a sign-in, so wrong ones here and there share one count per address and per network.
- **The same session only.** The code works for 2 minutes, once, only with the access token of the session that started it and with the PKCE verifier of the page's request. A code used from another session or with a wrong verifier is gone. A confirmation link sent to somebody else is therefore useless to the sender: the code returns to the app on that person's own phone.
- **Nothing lasts longer.** The tokens, the sign-in time in the device list and the 90-day end stay as they are.
- **A change in between ends it.** A password reset, a new password, a sign-out or a suspension before the last step cancels the confirmation.
- **The newest counts.** Starting a confirmation ends the earlier ones of that session.

The page has no "Forgot password?", because a reset signs every device out. The person finds it in the app.

Google always asks which account to use and Apple asks for confirmation, but neither always asks for a password. This is the same proof as at a sign-in.

## Data

Migration `063_session_confirmation.sql`:

- `user_sessions.confirmed_at`: when the person last confirmed. The four changes compare the later of the sign-in and this time with the last 10 minutes.
- `session_confirmations`: the session, keyed verifiers of both values, the PKCE challenge, the account's security stamp at the start, and the times. It holds no value that works, no address and no provider. The hourly session cleanup deletes rows an hour after they expire.

Security event: `session.confirmed`, with only the type, time and account. Wrong passwords are recorded as at a sign-in.

## Database roles

Confirmations run on `wecan_sessions` ([sessions-role.sql](../../../tools/sql/sessions-role.sql)), which still cannot change a sign-in time, an end or an owner. The roles of the four changes may only read `confirmed_at`. Existing databases need these grants after migration 063 (the scripts in `tools/sql` already hold them for new databases):

```sql
GRANT SELECT (confirmed_at), UPDATE (confirmed_at) ON wecan.user_sessions TO wecan_sessions;
GRANT SELECT (id, session_id, confirmation_verifier, credential_stamp, expires_at, approved_at, code_verifier,
              code_challenge, code_expires_at, used_at),
    INSERT (id, session_id, confirmation_verifier, credential_stamp, created_at, expires_at),
    UPDATE (approved_at, code_verifier, code_challenge, code_expires_at, used_at)
    ON wecan.session_confirmations TO wecan_sessions;
GRANT SELECT (confirmed_at) ON wecan.user_sessions TO wecan_password_reset, wecan_provider_links, wecan_account_deletion;
GRANT SELECT (id, expires_at), DELETE ON wecan.session_confirmations TO wecan_cleanup;
```

[registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts them on every test run.

## Rollout and rollback

Apply the migration and the grants before the new version starts, because the four changes read the new column. The previous version ignores both, so going back needs no database change.
