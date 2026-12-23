# 0003 — Issue WeCan tokens with OpenIddict in the API

Proposed for owner review · 2026-12-21 · Owner — backend maintainers

## Context

The [registration requirements](../features/registration/REGISTRATION_REQUIREMENTS.md#1-scope-and-architecture) select ASP.NET Core Identity for accounts and OpenIddict for OAuth and OpenID Connect. The [coding standard](../CODING_STANDARD.md#identity-provider-boundary) keeps token issuance and recovery with an identity provider unless a reviewed decision assigns them to the backend. This record is that decision. Today the API only validates access tokens from an external issuer configured through Authentication__Authority and maps issuer and subject to `wecan.users` ([0001](0001-profile-storage.md)). [0002](0002-identity-storage.md) stores accounts with Identity but issues no tokens.

The [registration design](../features/registration/REGISTRATION_DESIGN.md#review-first) defaults were confirmed by the owner on 2026-12-21: sign-in after completion, 15-minute access tokens, 30 days idle, 90 days absolute, a 24-hour draft clock from the first accepted start that never extends, and age on the server's UTC date.

## Decision

Host an OpenIddict 7.x authorization server inside the WeCan API deployment. Pin the latest stable 7.x release (7.9.0 at the time of writing) after license and vulnerability review. Do not adopt 8.0 previews. The backend becomes the token issuer and owns password sign-in, Google and Apple sign-in, refresh, revocation and password recovery.

| Area | Decision |
| --- | --- |
| Client | The Flutter app is a public client. Use authorization code with PKCE S256 through the system browser per [RFC 8252](https://www.rfc-editor.org/rfc/rfc8252.html). Register exact redirect URIs. No client secret in the app. |
| Sign-in pages | Serve minimal server-rendered sign-in, Google and Apple, recovery and sixth-device selection pages from the API. Use secure, HTTP-only, SameSite cookies scoped to the sign-in flow and anti-forgery tokens. Registration itself stays a JSON API. |
| Grants | Enable authorization code and refresh token only. Disable the password grant, implicit flow and client credentials for user tokens, following [RFC 9700](https://www.rfc-editor.org/rfc/rfc9700.html). |
| Access tokens | Signed JWT with type at+jwt, issuer = the WeCan public HTTPS origin, audience = the WeCan API, lifetime 15 minutes. Subject = `wecan.users.id`. Keep existing scopes such as profile:read and grant them only to user sessions. |
| Refresh tokens | Rolling refresh tokens with reuse detection. A reused token revokes its whole authorization. 30-day idle lifetime renewed on use. Enforce the 90-day absolute limit from the session's creation time and refuse refresh after it. |
| Sessions | One `user_sessions` row per signed-in device, linked to its OpenIddict authorization by identifier only. Never copy token material. Admit sessions under a per-account lock to enforce five devices. Revoking a session revokes its authorization. |
| Validation | Use OpenIddict validation with the local server and authorization entry validation so a revoked session stops working on the next request. Continue to check account status on protected requests. Accept one database lookup per request for this. |
| Upstream providers | Use the OpenIddict client for Google and Apple. Keep provider secrets server-side. Link identities through `wecan.user_logins` only. Never link by email. |
| Storage | OpenIddict applications, authorizations, scopes and tokens use the Entity Framework Core stores in the existing Identity context, in the `wecan` schema, created by a reviewed numbered SQL migration. Infrastructure owns registration. The API references no EF Core types. |
| Keys | Asymmetric signing and encryption keys from a managed key store outside source control. Development certificates only in development. Publish keys through discovery and rotate with overlap. Document purpose, access, rotation and revocation. |

### Registration credential

The 30-minute registration token is not an OpenIddict token. Issue an opaque random value after a successful OTP or provider verification. Store only a keyed hash with the draft ID, issue time and an expiry of the earlier of 30 minutes or the draft deadline. Validate it with a dedicated authentication scheme accepted only by the seven protected registration routes. Normal API policies reject it. Revoke all credentials for a draft on re-verification, completion and expiry. Binding to an app installation key with proof of possession is added before launch, as recorded under owner answers.

### Existing tokens and GetCurrentUser

Keep the external-issuer path until a separate decision retires it. When a token comes from the WeCan issuer, resolve the account by `id` from the subject. Otherwise keep the existing issuer and subject lookup. Both paths keep the same response, status and suspension rules, and both need regression tests before release.

### Anonymous endpoints

The fallback policy stays authenticated. Allow anonymous access only to an explicit list: OpenID Connect discovery and keys, authorize, token, end-session, the sign-in pages, and registration start, verify-otp and resend-otp. Extend the route policy tests to name each one and prove every other route still returns 401. Rate-limit each anonymous endpoint.

## Alternatives

- **External provider (Auth0, Entra External ID, Cognito, Keycloak).** Less security code to own, but recurring cost, user data outside WeCan's control and limited support for WhatsApp OTP and the agreed registration flow. Rejected for launch against the requirement for control and low cost. Revisit if operating the server proves too costly.
- **Native password fields with the password grant.** Smoother sign-in screen, but the grant is deprecated by RFC 9700 and exposes passwords to the client. Rejected.
- **Hand-written JWT issuance.** Avoids a dependency but reimplements refresh rotation, revocation, discovery and key rollover. Rejected.

## Tradeoffs

The backend now owns credential security, key management, recovery and incident response, which raises the bar for review. Sign-in shows a system browser sheet instead of native fields. The sign-in pages add cookies and HTML to an otherwise JSON API. Per-request authorization checks add database load. In return, WeCan keeps user data in one PostgreSQL database with one stable user ID.

## Rollout and rollback

1. Add packages through Directory.Packages.props and review lock files. Add the OpenIddict, registration credential, OTP rate-limit and idempotency tables in a new numbered migration. Never edit 002 to 004.
2. Keep OpenIddict endpoints disabled by configuration until signing keys, redirect URIs and provider credentials are configured for the environment. Startup fails if enabled without them.
3. Ship the smallest flow first: email registration, sign-in, refresh and `GET /api/v1/users/me` with a WeCan token. Add WhatsApp, Google and Apple later on the same path.
4. Rollback disables the endpoints and keeps the tables. Revoke all issued authorizations if keys or tokens may be exposed.

## Owner answers

Recorded 2026-12-23. The owner asked for the recommended option on each question.

1. **Device binding.** Start with an opaque bearer registration credential plus the rate limits in the [registration design](../features/registration/REGISTRATION_DESIGN.md#5-operational-defaults). Binding to an app installation key with proof of possession is required before production launch and is tracked as a release blocker.
2. **Hosting and key store.** Not decided. Required before any production deployment. OpenIddict endpoints stay disabled by configuration until a managed key store is configured, per rollout step 2.
3. **Issuer domain.** Use a dedicated auth subdomain, for example `https://auth.wecan.<domain>`, separate from the API origin. The exact domain is set when hosting is chosen.

## Implementation notes

Recorded 2026-12-23 with step 2A ([TOKEN_SERVER.md](../features/login/TOKEN_SERVER.md)).

1. **Version.** OpenIddict 7.10.1, the latest stable 7.x release on that date. Apache-2.0 licence. No known vulnerabilities in the resolved packages at restore time.
2. **Storage.** The OpenIddict stores use their own context, `TokenStore`, in the same database and `wecan` schema, rather than the Identity context. Each context then runs as its own least-privilege role: `wecan_tokens` for requests, and `wecan_token_clients` only to register the app client at startup. The tables are still created by a reviewed numbered migration (011).
3. **PKCE.** OpenIddict also offers the `plain` method by default. WeCan removes it and refuses requests that omit the method, so only S256 is possible.
4. **Logging.** OpenIddict logs the PKCE code verifier in clear at Information. Its categories are held at Warning.
5. **Sign-in page (2B).** Served at the authorization endpoint itself, after OpenIddict has validated the request, so there is no separate login route and no return-address parameter to validate. No sign-in cookie is issued: each authorization request asks for the password, and the only cookie is the anti-forgery cookie. Password checks use their own role, `wecan_signin`, which cannot change accounts. Lockout uses limits shared through the database, per email address and per network, instead of Identity's per-account lockout counters, so addresses without an account are limited the same way and no account can be detected by locking it. See [SIGN_IN.md](../features/login/SIGN_IN.md).
6. **Device sessions (2C).** Each sign-in creates a `user_sessions` row linked by identifier to its OpenIddict authorization, and tokens carry its id as `sid`. The five-device limit is checked under a per-account advisory lock; a sixth device picks one to sign out with a single-use, 5-minute choice token stored only as a hash. A custom token-endpoint handler refuses codes and refresh tokens once the session ended or the account is inactive, and caps each refresh token at the session's 90-day end. The refresh-token reuse grace is set explicitly to 30 seconds. `device_key` is optional until installation-key binding. See [SESSIONS.md](../features/login/SESSIONS.md).
7. **API validation (2D).** OpenIddict validation runs with the local server and the API audience. The API routes a bearer token by its claimed issuer: WeCan's goes to OpenIddict validation, any other to the external JWT validation, which is unchanged. Instead of OpenIddict's authorization entry validation, one query per request checks the device session and the authorization's status together, which covers the same revocations with one database round trip. Account status stays with each operation. WeCan tokens resolve the account by id among accounts without an external issuer. See [ACCOUNT_TOKENS.md](../features/login/ACCOUNT_TOKENS.md).
8. **Managing devices (2E).** A new scope, `sessions:manage`, lets a WeCan token list and sign out the devices of its own account; external tokens have no session and are refused. A sign-out marks the session row first and then revokes the OpenIddict authorization and tokens, so the per-request check stops the device even if revocation fails. Each new session is announced by email to the confirmed address, read through the accounts role; until installation-key binding, every sign-in counts as a new device. See [MANAGE_DEVICES.md](../features/login/MANAGE_DEVICES.md).
9. **Google sign-in (4A).** The OpenIddict client and its maintained Google integration run in the API; the client protects its state with the token server's keys. The callback does not sign in by itself: it stores a single-use, 5-minute ticket bound to the exact authorization request, in a SameSite=Lax cookie because the browser arrives from Google. A new person is returned to the app with a one-time `registration_code` bound to the request's PKCE challenge, which the app exchanges for the registration token; a provider sign-up has no password. An identity without a link whose verified address another account has is refused, not linked. Provider sign-in runs on its own role, `wecan_external_signin`, which cannot create accounts or links. See [GOOGLE_SIGN_IN.md](../features/login/GOOGLE_SIGN_IN.md).
10. **Apple sign-in (4B).** Apple uses the same client, ticket, handoff and role as Google. Its callback accepts Apple's cross-site form post, protected by the OpenIddict state and its SameSite=None correlation cookie, and the server signs an ES256 client assertion with the Sign in with Apple key instead of holding a client secret. Apple's authorization endpoint takes no PKCE; the state, correlation cookie and nonce bind its answer. Relay addresses are stored as the account email; Apple's unsigned name field is ignored. Apple token revocation at account deletion is due in Phase 5, before App Store submission. See [APPLE_SIGN_IN.md](../features/login/APPLE_SIGN_IN.md).
11. **Linking providers (4C).** A provider identity whose verified address belongs to an account is linked only after that account's password, on the sign-in page: a single-use, 5-minute offer in an HTTP-only cookie, bound to the authorization request's client, return address, state and PKCE challenge, is accepted by the next correct password for the active account that still has that address. The app lists sign-in methods and removes a link with the new scope `sign-in-methods:manage`; removal needs a session that signed in within 10 minutes and never removes the last way to sign in. Each change is emailed to the account. Linking and unlinking run on their own role, `wecan_provider_links`, which cannot read password hashes. Linking from the app's settings screen, without a sign-in, waits for the app. See [PROVIDER_LINKING.md](../features/login/PROVIDER_LINKING.md).
12. **Account deletion (5A).** The app asks with the new scope `account:delete` from a session that signed in within 10 minutes; every session and its authorization end at once and the account waits 30 days as PendingDeletion. A correct sign-in during that time shows a choice instead of a session, and only "Keep my account" (a single-use, 5-minute, hashed choice bound to the credential stamp) cancels. A job then clears the account row of personal data, keeps it as an anonymous Deleted row for audit records, frees the address and number and holds the username 90 days. Apple's refresh token is now kept, encrypted with a key derived from the verification key and bound to the Apple subject, because Apple's revocation needs one (TN3194); it is revoked at the request. Deletion runs on its own role, `wecan_account_deletion`. Apple's server-to-server notifications, accepted only when signed by Apple for WeCan, sign out the linked account on revoked consent and, when the Apple ID is deleted, remove the link or, for an account with no other way in, schedule its deletion. See [ACCOUNT_DELETION.md](../features/users/ACCOUNT_DELETION.md).
13. **Account deactivation (5B).** The app asks with the new scope `account:deactivate`, separate from `account:delete`, from a session that signed in within 10 minutes; every session and its authorization end at once and the account becomes Deactivated with nothing removed. As with deletion, a correct sign-in shows a choice instead of a session, and only "Reactivate my account" (a single-use, 5-minute, hashed choice bound to the credential stamp) makes it active and signs in. It runs on the account deletion role, now the role for every change of an account's state by its holder. See [ACCOUNT_DEACTIVATION.md](../features/users/ACCOUNT_DEACTIVATION.md).
14. **Name changes (5C).** Changing the display name and username needs the new scope `profile:edit`, separate from `profile:read` so a token that only shows the profile cannot change it. Reading the names needs only `profile:read`. No recent sign-in is required: a name change is visible, reversible after its wait, recorded as an event, and cannot lock anyone out. The changes run on their own role, `wecan_account_names`. See [NAME_CHANGES.md](../features/users/NAME_CHANGES.md).
