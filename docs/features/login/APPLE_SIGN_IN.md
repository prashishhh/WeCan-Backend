# Login 4B — sign in with Apple

Step 4B adds "Continue with Apple" to the [sign-in page](SIGN_IN.md). It reuses everything [Google sign-in](GOOGLE_SIGN_IN.md) built: the ticket, the authorization request that decides what the identity leads to, the sign-up handoff to the app and the account without a password. Only the Apple callback, its settings and the client assertion are new. As for Google, identities are linked through `wecan.user_logins` only, never by email address.

App Store review guideline 4.8 asks an app that offers a third-party sign-in such as Google to also offer an option that limits data collection to name and email and lets the person hide their address. Sign in with Apple meets it.

## Operations

| Operation | Route | Who calls it | Answer |
| --- | --- | --- | --- |
| SignIn (existing) | `POST /connect/authorize` with `provider=apple` | The sign-in page's Apple button | 302 to Apple |
| GetSignInPage (existing) | `GET /connect/authorize` with `provider=apple` | The app, to [skip the page](SIGN_IN.md#straight-to-google-or-apple) | 302 to Apple |
| CompleteAppleSignIn | `POST /connect/callback/apple` | Apple's form post, in the browser | 302 back to the authorization request, with a ticket cookie |
| GetSignInPage (existing) | `GET /connect/authorize` with the ticket cookie | The browser, after the callback | As for Google, with `provider=apple` next to a `registration_code` |
| RedeemRegistrationHandoff (existing) | `POST /api/v1/registration/provider-handoff` | The app | As for Google |

The Apple button and callback exist only when all of `Apple__ClientId`, `Apple__TeamId`, `Apple__KeyId` and `Apple__KeyPath` are set. Some but not all of them, a missing or unreadable key file, or a key that is not a P-256 EC key stops startup. Every route answers 404 while the token server is off.

## How it differs from Google

- **Form post.** Apple returns the person with a cross-site `POST` (`response_mode=form_post`) instead of a redirect, so the callback accepts a small form (16 KB, 16 fields) and has no anti-forgery field, which Apple cannot send. The OpenIddict state token and its correlation cookie protect it instead. That cookie is `SameSite=None; Secure; HttpOnly`, because a Lax cookie is not sent on a cross-site POST. The ticket cookie that follows stays SameSite=Lax: the callback's redirect back to the authorization request is a top-level GET.
- **No client secret.** For each code exchange the server signs a short-lived ES256 client assertion with the Sign in with Apple key: issuer the Team ID, subject the Services ID, audience Apple, header `kid` the Key ID. The `.p8` file never leaves the server and is read once at startup; the settings object never prints it.
- **No PKCE at Apple.** Apple's authorization endpoint does not take a PKCE challenge, so the OpenIddict client sends none. The code is bound to the browser by the state and correlation cookie, and the identity token by the nonce. The app's own request to WeCan still uses PKCE S256, as always.
- **Address.** Apple may share the person's real address, a private relay address such as `abc123@privaterelay.appleid.com`, or, if the Apple ID has none to share, no address. Apple sends `email_verified` as the string `"true"`, which counts as verified. A relay address is stored as the account's email: mail to it reaches the person through Apple (see [Before launch](#before-launch)). With no address, the account has no email and no welcome message is sent.
- **Name.** Apple sends the person's name only on the first sign-in, in an unsigned `user` form field. It is ignored: the person types their name in the personal details step, like every other sign-up.
- **Subject.** Apple's `sub` (such as `001234.abcdef….1234`) is stable for WeCan's team and is the only identifier stored, in `user_logins` as (`Apple`, subject).

Every case in the Google table applies the same way, with the page titled "Apple sign-in didn't finish". An answer brought to the other provider's callback is refused: each callback takes only its own provider's answer.

## Settings

| Setting | Where it comes from |
| --- | --- |
| `Apple__ClientId` | The Services ID identifier, such as `com.wecan.signin` |
| `Apple__TeamId` | Apple Developer account, Membership details, Team ID (10 characters) |
| `Apple__KeyId` | Keys, the Sign in with Apple key's Key ID (10 characters) |
| `Apple__KeyPath` | Path of the downloaded `AuthKey_<KeyId>.p8`, for example `.local/apple/AuthKey_ABC123DEFG.p8` |
| `Apple__AppBundleId` (optional) | The app's bundle ID, such as `com.wecan.app`, accepted as the audience of Apple's server-to-server notifications besides the Services ID |

`.gitignore` ignores `*.p8` and `.local/`. In production the key comes from the secret store chosen with the hosting.

No database change: migration 015 already allows Apple drafts (method 4), tickets and links, and the `wecan_external_signin` role covers both providers.

## Setting up Apple (one time, once the Apple Developer Program is paid)

The Apple Developer Program costs $99 a year. A company account needs a D-U-N-S number, which can take a few weeks, so enrol two to four weeks before App Store submission.

1. In [developer.apple.com/account](https://developer.apple.com/account), open **Certificates, Identifiers & Profiles**, then **Identifiers**. Create or open the app's **App ID** (bundle ID such as `com.wecan.app`) and tick **Sign in with Apple** (as a primary App ID).
2. Create a **Services ID** (the plus button, then Services IDs), with the description "WeCan sign-in" and an identifier such as `com.wecan.signin`. This identifier is `Apple__ClientId`.
3. Open the Services ID, tick **Sign in with Apple** and click **Configure**. Choose the App ID from step 1 as primary. Under **Domains and Subdomains** add the auth domain, and under **Return URLs** add the issuer plus `connect/callback/apple`, for example `https://auth.example.com/connect/callback/apple`. Apple accepts only HTTPS on a real domain: no `localhost`, no IP address. Apple also requires a **Server-to-Server Notification Endpoint**: enter the API address plus `api/v1/apple/notifications`, for example `https://api.example.com/api/v1/apple/notifications` ([ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md#apples-notifications)).
4. Under **Keys**, create a key named "WeCan Sign in with Apple", tick **Sign in with Apple**, configure it with the App ID, and register it. Download the `.p8` file: Apple lets it be downloaded only once. Note its **Key ID**.
5. Copy the **Team ID** from **Membership details**.
6. Put the key file in `.local/apple/` and the four values into `.env`. Never paste the key or its contents into chat, email or Git.
7. Under **Sign in with Apple for Email Communication** (in Services), register the domain WeCan sends mail from, with SPF set up, so that mail to private relay addresses is delivered.

## Local testing

Automated tests use a fake Apple that serves discovery, signing keys and the token endpoint, checks the ES256 client assertion against the key it generated, and posts its answer as Apple does, so no Apple account is needed. To try the real Apple from a Mac, the issuer must be a public HTTPS address that forwards to the local API (a tunnel), and that address's callback must be registered as a Return URL.

## Phase 5: account deletion and Apple token revocation

App Store review guideline 5.1.1(v) requires in-app account deletion, and Apple asks apps that use Sign in with Apple to revoke the person's Apple tokens when the account is deleted, through Apple's revocation endpoint (`https://appleid.apple.com/auth/revoke`) with the same client assertion. Step 5A does this ([ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md)):

- Apple's refresh token is kept, encrypted, at each Apple sign-in, because revocation needs a token (TN3194). This replaces the earlier plan to confirm with Apple once more at deletion.
- The deletion request revokes it at Apple's revocation endpoint with the same client assertion, so no new settings are needed. If that fails, the deletion goes ahead and the app shows the manual steps.
- Completing the deletion removes the account's `user_logins` row, so a later Apple sign-in with the same Apple ID starts a new sign-up.

Apple also notifies the server when a person stops using Sign in with Apple for WeCan or deletes their Apple ID (server-to-server notifications, `POST /api/v1/apple/notifications`). See [ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md#apples-notifications).

## Before launch

- The Apple Developer Program enrolled, the Services ID's production Return URL on the final auth domain, and the key in the production secret store.
- The sending domain registered for Apple's private email relay (step 7), or welcome, new-device and reset emails to relay addresses are not delivered.
- Apple's button guidelines: the page shows a black text button "Continue with Apple"; add the Apple logo per Apple's Human Interface Guidelines before launch.
- The server-to-server notification endpoint registered on the Services ID (step 3), on the production API address.
