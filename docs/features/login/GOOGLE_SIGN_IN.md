# Login 4A — sign in with Google

Step 4A adds "Continue with Google" to the [sign-in page](SIGN_IN.md). It follows [decision 0003](../../decisions/0003-token-issuance.md): the server talks to Google through the OpenIddict client, so the Google client secret never reaches the app, and identities are linked through `wecan.user_logins` only, never by email address. Apple (step 4B) uses the same design with its own callback, see [APPLE_SIGN_IN.md](APPLE_SIGN_IN.md).

## Operations

| Operation | Route | Who calls it | Answer |
| --- | --- | --- | --- |
| SignIn (existing) | `POST /connect/authorize` with `provider=google` | The sign-in page's Google button | 302 to Google |
| GetSignInPage (existing) | `GET /connect/authorize` with `provider=google` | The app, to [skip the page](SIGN_IN.md#straight-to-google-or-apple) | 302 to Google |
| CompleteGoogleSignIn | `GET /connect/callback/google` | Google's redirect, in the browser | 302 back to the authorization request, with a ticket cookie |
| GetSignInPage (existing) | `GET /connect/authorize` with the ticket cookie | The browser, after the callback | A code for the app, the device choice, a page, or `registration_code` |
| RedeemRegistrationHandoff | `POST /api/v1/registration/provider-handoff` | The app | 200 with a registration token |

Every route here answers 404 while the token server is off. The Google button and the callback exist only when both `Google__ClientId` and `Google__ClientSecret` are set; one without the other stops startup.

## The flow

1. **Choose Google.** The Google button is a separate form on the sign-in page, so nothing typed into the password form travels with it. It repeats the authorization request and the anti-forgery field, so the token server checks the request again. The server stores the request's address in the OpenIddict client's protected state and sends the browser to Google with PKCE S256, a nonce, the `openid email` scopes and `prompt=select_account`. When the app names Google in its request (`provider=google`), the page is skipped and this step happens at once.
2. **Google answers.** At `/connect/callback/google` the OpenIddict client checks the state and its browser-bound correlation cookie, redeems the code with the client secret, and checks Google's signed identity token: issuer, audience, nonce, lifetime and signature against Google's published keys. The server keeps the subject (`sub`), plus the email address only when Google marks it verified. An unverified address is dropped and proves nothing.
3. **Ticket.** The callback stores a single-use ticket, valid 5 minutes, bound to a SHA-256 digest of the exact authorization request address it returns to. Only a keyed verifier (HMAC with Registration:VerificationKey) is stored. The random ticket goes into an HTTP-only cookie `__Host-wecan-external` (Secure, SameSite=Lax, path `/`). It is Lax because the browser arrives from Google's site, and a Strict cookie is not sent then.
4. **Back at the request.** The authorization request takes the cookie, deletes it, and ends the ticket in the same statement that reads it. A ticket for another request, or used, or expired, leads nowhere: the normal page is shown.
   - **Linked identity.** The account goes through the same device admission as a password sign-in: the five-device limit and choice, the new-device email, and 403 for an account that may not sign in. The app gets an ordinary authorization code.
   - **Address in use.** No identity is linked yet, but another account has Google's verified address. Nothing is linked by email. The page offers to link Google once the person signs in to that account with its password, see [PROVIDER_LINKING.md](PROVIDER_LINKING.md) (step 4C).
   - **New person.** A verified sign-up draft is started (or the identity's live draft resumed), and the browser goes to the app's registered return address with `registration_code`, `state` and `provider=google` instead of `code`. After the sign-up the app sends `provider=google` to come straight back to Google.
5. **Handoff.** The app checks `state`, then posts `{"registrationCode": "...", "codeVerifier": "..."}` with the PKCE verifier of the same authorization request. The code is random, single-use, valid 2 minutes and bound to that request's S256 challenge, so a code intercepted on the way to the app is useless. A wrong verifier also ends the code. The answer is like a verified code's: a 30-minute registration token with `nextStep` `resumeRegistration`.
6. **Sign-up.** The app continues with personal details, username and consents as for email ([PROFILE_STEPS.md](../registration/PROFILE_STEPS.md)), then completes with `{}`: no password ([COMPLETION.md](../registration/COMPLETION.md)). The account gets Google's verified address as its confirmed email (or none), no password hash, and a `user_logins` row (`Google`, subject) in the same transaction. The welcome email goes to that address. The person then signs in with Google.

| Case | Answer |
| --- | --- |
| Callback with a forged, replayed or another browser's state | 400 page "Google sign-in didn't finish"; Google is not called |
| Person cancels at Google | 302 back to the sign-in page, no ticket. The address leaves `provider` out, so the page is shown |
| Identity token with a bad signature, issuer, audience or nonce | No ticket; the page is shown again |
| Handoff code unknown, used, expired or with a wrong verifier | 400 `invalid_or_expired_code` |
| Malformed handoff body or unknown field | 400 |
| `{"password": ...}` at completion of a Google sign-up | 400 `password_not_accepted`; nothing saved |
| Completion when another account took the address or identity meanwhile | 409 `identity_conflict` |

## Races

- Two sign-ins of one identity run one after the other under a transaction-level advisory lock on the identity, and a unique index allows one draft per identity.
- The draft is locked before the link is read. A completion that commits while a sign-in waits has removed the draft and created the link, and the sign-in then sees the link.
- An expired draft of the identity is replaced through `wecan.remove_expired_provider_draft`, a SECURITY DEFINER function that removes only that identity's expired draft. The role has no DELETE on drafts.
- At completion the primary key of `user_logins` decides a race for one identity, and the unique email index a race for one address.

## Data

Migration `015_external_sign_in.sql`:

- `pending_registrations`: `destination` may be null; new `login_provider`, `provider_key` and `provider_email`. A check ties them to the method: email and phone drafts have a destination and no provider fields; Google (3) and Apple (4) drafts have a provider key, no destination and are verified from the start.
- `external_sign_in_tickets`: keyed verifier, request digest, provider, subject, verified email, at most 5 minutes, `used_at`.
- `registration_handoffs`: keyed verifier, draft, S256 challenge, at most 2 minutes, `used_at`. Deleted with the draft.
- Cleanup deletes expired tickets and handoff codes an hour after they expire ([CLEANUP.md](../registration/CLEANUP.md)).

Security events, with no identity, address or secret: `login.external_authenticated` (with the account), `login.external_address_in_use`, `registration.provider_started` and `registration.handoff_redeemed`.

## Database role

The new role `wecan_external_signin` in [tools/sql/external-signin-role.sql](../../../tools/sql/external-signin-role.sql), connected through ConnectionStrings__WeCanExternalSignIn, which the API requires while the token server is on. It stores and ends tickets and handoff codes, reads links and email lookup keys, starts provider drafts and issues their registration tokens, and adds events. It cannot read passwords, profiles or addresses, link identities or create accounts. Only `wecan_accounts` links, at completion.

Existing roles need these grants when an existing database is upgraded (the scripts in `tools/sql` already hold them for new databases):

```sql
GRANT SELECT (login_provider, provider_key, provider_email) ON wecan.pending_registrations TO wecan_accounts;
GRANT SELECT (login_provider, provider_key), INSERT (login_provider, provider_key, provider_display_name, user_id)
    ON wecan.user_logins TO wecan_accounts;
GRANT SELECT (id, expires_at), DELETE ON wecan.external_sign_in_tickets TO wecan_cleanup;
GRANT SELECT (id, expires_at), DELETE ON wecan.registration_handoffs TO wecan_cleanup;
```

## Setting up Google (one time, with the admin@ account)

The Google Cloud project is owned by admin@, with techsupport@ as second owner. Nothing here costs money.

1. Open [console.cloud.google.com](https://console.cloud.google.com), signed in as admin@. Create a project named **WeCan** (or pick it at the top).
2. Go to **Google Auth Platform** (search "Google Auth Platform" in the top bar) and click **Get started**. Fill in **Branding**: app name "WeCan", the support email, and a developer contact email. Choose **External** as the audience.
3. Under **Audience**, while the app is in **Testing**, add the Google accounts that may try it under **Test users**. Publish to **In production** before launch; asking only for the email address needs no Google verification review.
4. Under **Data access**, nothing needs to be added: `openid` and `email` are basic scopes.
5. Under **Clients**, click **Create client**, choose **Web application**, and name it "WeCan server". Under **Authorized redirect URIs** add the issuer plus `connect/callback/google`, for example `http://127.0.0.1:5080/connect/callback/google` on the Mac. The production address is added later, when hosting is chosen.
6. Click **Create** and copy the **Client ID** and **Client secret** straight into `.env` as `Google__ClientId` and `Google__ClientSecret`. Never paste them into chat, email or Git.

The Android and iOS app clients are not needed for this design: the app opens the server's sign-in page, and only the server talks to Google.

## Local testing

After pulling, run `bash tools/local-db.sh reset`: it applies migration 015, creates the role and adds ConnectionStrings__WeCanExternalSignIn to `.env` without changing other values. Add the two Google values, then `bash tools/run-local.sh`. Open the authorization request from the Postman collection in a browser: the page shows "Continue with Google". After Google, a new person lands on the app's return address with `registration_code`; redeem it with the request's code verifier at `/api/v1/registration/provider-handoff` and continue the sign-up with the token.

Automated tests use a fake Google that serves discovery, signing keys and the token endpoint, so no real account is needed.

## Before launch

- The production redirect URI on the final auth domain, and the app published "In production" in Google Auth Platform.
- If Google is unreachable when the button is pressed or `provider=google` is sent, OpenIddict answers with its own short error text instead of the WeCan page.
