# Login 2B — sign-in page

Step 2B lets a registered person sign in to the app with their email address and password (since [step 3C](PHONE_SIGN_IN.md) also with a verified phone number), as decided in [ADR 0003](../../decisions/0003-token-issuance.md). It builds on the [token server](TOKEN_SERVER.md) from step 2A. Devices, the five-device limit and the 90-day limit are added by [step 2C](SESSIONS.md). Since [step 2D](ACCOUNT_TOKENS.md) the access tokens issued here work on `/api/v1/users/me`.

## How the app signs in

1. The app creates a random PKCE verifier and opens the system browser (ASWebAuthenticationSession on iOS, Custom Tabs on Android) at `/connect/authorize` with `client_id=wecan-app`, its return address, `response_type=code`, `scope=profile:read offline_access`, a random `state`, and the verifier's S256 challenge. It may add `login_hint` with the address the person just registered, or `provider` to skip the page (see [below](#straight-to-google-or-apple)).
2. The token server checks the request. A valid one gets the sign-in page; anything else is refused without showing it.
3. The person enters their email address or phone number and password. On success the browser goes back to the app's return address with a single-use code and the same `state`.
4. The app sends the code and its verifier to `/connect/token` and receives a 15-minute access token and a refresh token.

The app never sees the password, and the page never sees the tokens.

### The page

The page has the look of the app: "Welcome back", the WeCan logo, the form, and below it Apple and Google when they are configured. The [account page](../users/ACCOUNT_PAGE.md) and the device, deletion and reactivation choices share its style.

- "Sign in" is the first button in the form's HTML, because the keyboard's Go key presses the first one. The style moves "Forgot password?" above it.
- The page has no back button, because the browser window already has one: Cancel on iOS, X on Android. Closing the window returns nothing to the app, which treats it as a normal return to the previous screen.
- The [device choice](SESSIONS.md) keeps its Cancel button. It posts `action=cancel`: the server checks no password, records nothing and returns `access_denied` to the app with the request's `state`. The app treats that the same way, not as an error.
- The Apple and Google buttons are white with a thin border, because [Apple](https://developer.apple.com/design/human-interface-guidelines/sign-in-with-apple) and [Google](https://developers.google.com/identity/branding-guidelines) set the colors and logos of their buttons. Do not recolor them to match the app.

### Straight to Google or Apple

A person who already tapped "Continue with Google" or "Continue with Apple" in the app should not tap it again on the page. The app adds `provider=google` or `provider=apple` to the authorization request, and the server answers with the same redirect to the provider as the page's own button.

- The token server still checks the whole request first, and `prompt=none` still returns `login_required`.
- The parameter is left out of the address the browser returns to. A person who comes back signed in continues, and one who cancelled at the provider sees the normal page, so nobody is sent out in a loop.
- A repeated, unknown, empty or unconfigured value shows the normal page. The values are lowercase.
- Skipping the page does not skip the person: Google always asks which account to use (`prompt=select_account`), and Apple asks for confirmation. Keep Google's account choice, because without it another app on the phone could start a sign-in that finishes with no tap at all.
- A new person returns to the app with `registration_code`, `state` and `provider`, which names the provider they used. After the sign-up the app sends the same value to go straight back to it.

### Confirming a signed-in device

Opened with `session_confirmation`, the page shows "Confirm it's you" and signs nobody in. It proves who is using a device that is already signed in, before a sensitive change: see [SESSION_CONFIRMATION.md](SESSION_CONFIRMATION.md).

### Forgot password

Under the form, "Forgot password?" posts the page with `action=forgot-password`. The server checks only the anti-forgery field and the request, ignores a typed password, records nothing and issues no code. It redirects the browser to the app's registered return address with `password_reset=requested`, the request's `state` and, when one was typed, the email address or phone number as `login_hint`. The app closes the browser, runs the reset on its own screens with the [forgot-password routes](PASSWORD_RESET.md), and then opens a new sign-in request with the same `login_hint`.

| Operation | Route | Answer |
| --- | --- | --- |
| GetSignInPage | `GET /connect/authorize` | 200 with the form; 302 to Google or Apple with `provider`. `prompt=none` goes back to the app with `login_required`, because signing in always needs the password |
| SignIn | `POST /connect/authorize` | 302 to the app with a code; 200 with the form again after a wrong address or password, or with the device choice when five devices are signed in ([SESSIONS.md](SESSIONS.md)); 403 for an account that may not sign in; 302 to the app with `password_reset=requested` after "Forgot password?" and with `access_denied` after Cancel; 429 with Retry-After when limited; 400 when the page expired |

Both are anonymous by design and rate limited, and are in the reviewed anonymous list and the [OpenAPI contract](../../../contracts/openapi.json).

## Who can sign in

Only an account with a verified email address, a password and status Active. The check runs in this order:

1. **Network limit.** 20 attempts per client address in 15 minutes.
2. **Email limit.** 10 attempts per email address in 15 minutes, counting right and wrong passwords alike. The 11th waits for the window to end, even with the right password.
3. **Password.** Checked with ASP.NET Core Identity's hasher.
4. **Account state.** Suspended, deleted and banned accounts are refused. After the right password or provider, a suspended or banned person sees the [account page](../users/ACCOUNT_PAGE.md) with 403: why, until when, an appeal and the deletion of the account. After the right password, an account pending deletion is offered "Keep my account" ([ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md)) and a deactivated one "Reactivate my account" ([ACCOUNT_DEACTIVATION.md](../users/ACCOUNT_DEACTIVATION.md)) instead of a session.

Both limits are counted in the database, so every server shares them, and both start their window with the first attempt. A refused attempt costs no password hashing.

## Not revealing who has an account

- An unknown address, a malformed one, an account without a password and a wrong password all give the same page with the same message.
- When no account matches, the password is still hashed against a decoy, so the answer takes about as long.
- The email limit applies in the same way to addresses without an account, so being locked reveals nothing either.
- The page only says the account cannot sign in after the right password, which an outsider does not have.
- The form itself reads nothing from the database.

## Page security

- **No sign-in cookie.** The page signs nobody in for later: every authorization request asks for the password. The only cookie is the anti-forgery cookie, `__Host-wecan-signin`: HTTPS only, HTTP-only and same-site strict. A post without a matching anti-forgery field is refused before the password is looked at.
- **Locked-down page.** A Content-Security-Policy allows only the page's own style block (by hash), no scripts, no image files, no frames (`frame-ancestors 'none'`, `X-Frame-Options: DENY`) and no base address change. Responses are `no-store` and send no referrer, because the address holds the request's `state`.
- **Everything encoded.** Every value written into the page, including the request's own parameters and the login hint, is HTML-encoded.
- **Checked twice.** The authorization request travels with the form as hidden fields and the token server validates it again on post. Changing the return address, client or PKCE method there is refused.
- **Codes and refresh tokens.** A code works once, lasts 2 minutes and needs the PKCE verifier. Using a code a second time revokes the tokens it produced. Refresh tokens rotate on every use. An old one used again more than 30 seconds after its replacement was issued ends the whole sign-in, including the newest token. The 30 seconds is a grace for a response lost on a mobile network, set explicitly in step 2C; see [SESSIONS.md](SESSIONS.md#refresh-tokens).

## Data and logs

Password checks use the `wecan_signin` role from [signin-role.sql](../../../tools/sql/signin-role.sql). It can read only an account's id, email lookup key, confirmation flag, password hash, status and security stamp, and can add security events. The stamp is passed on to the session check, so a sign-in that races a [password reset](PASSWORD_RESET.md#sign-ins-that-race-a-reset) gets no session. It cannot change any account, read events back, or reach any other table. A hash in an older format still verifies but is not upgraded, because the role cannot write passwords; every hash written so far uses the current format.

Each attempt records one security event with only its type, time and, when known, the account: `login.succeeded`, `login.failed`, `login.refused`, `login.limited` or `login.device_limit`. Addresses, passwords and network addresses are never recorded. Events follow the existing retention clean-up.

Neither the password nor the email address reaches any log, at any level. A test signs in with logging at Trace and checks every entry.

## Configuration and local testing

`ConnectionStrings:WeCanSignIn` is required when the token server is on. `bash tools/local-db.sh reset` creates the role and adds the setting to `.env`. On the local plain-HTTP issuer the anti-forgery cookie drops the `__Host-` prefix and the HTTPS requirement, in Development only.

Without the Flutter app, open this in a browser while `bash tools/run-local.sh` is running, after registering an account:

```
http://127.0.0.1:5080/connect/authorize?client_id=wecan-app&redirect_uri=com.wecan.app:/oauth/callback&response_type=code&scope=profile:read%20offline_access&state=test&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256
```

After signing in, the browser tries to open `com.wecan.app:/oauth/callback?code=...`, which fails without the app. The code in that address can be redeemed with the matching verifier `dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk` (the example pair from RFC 7636, for testing only).

## Rollback

Set `TokenServer:Enabled` to false. The page and the token endpoints disappear; no table changed in this step.
