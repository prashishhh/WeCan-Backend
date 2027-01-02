# Login 2E — manage my devices

Step 2E lets a person see the devices signed in to their account and sign them out from the app, and emails them when a new device signs in. This is what the [registration design](../registration/REGISTRATION_DESIGN.md#5-operational-defaults) asks for under session control: "Notify on new devices. Support session listing, single-device logout and logout of all other devices." It builds on [device sessions](SESSIONS.md) (2C) and the [per-request session check](ACCOUNT_TOKENS.md) (2D). With this step, Phase 2 (login) is complete.

## Operations

All four need a WeCan access token with the new `sessions:manage` scope, and act only on the caller's own account. The app asks for the scope when it signs in (`scope=profile:read sessions:manage offline_access`). A token from an external provider has no device session, so it gets 403.

| Operation | Route | Answer |
| --- | --- | --- |
| ListSessions | `GET /api/v1/sessions` | 200 with `sessions`: `id`, `device`, `signedInAt`, `lastUsedAt` and `current` for each live device, most recently used first |
| SignOutSession | `DELETE /api/v1/sessions/{id}` | 204; 404 for a session of another account, an unknown one or one that already ended |
| SignOutCurrentSession | `DELETE /api/v1/sessions/current` | 204. The app's log-out: its tokens stop working, so it discards them |
| SignOutOtherSessions | `DELETE /api/v1/sessions/others` | 204, also when there was nothing to sign out |

Missing or ended token: 401. Missing scope, external token or inactive account: 403. Responses are `no-store`.

## Who can do what

| Caller | List | Sign out own device | Sign out another account's device |
| --- | --- | --- | --- |
| Anonymous | 401 | 401 | 401 |
| WeCan token without `sessions:manage` | 403 | 403 | 403 |
| External provider token | 403 | 403 | 403 |
| Suspended account | 403 | 403 | 403 |
| Owner with a live session | 200, own devices only | 204 | 404, the same as a missing session |

The account and the calling session always come from the validated token, never from the request. A sign-out matches only live sessions of that account in the same `UPDATE`, so another account's session is never touched and the answer reveals nothing about it.

A device can also [confirm who is using it](SESSION_CONFIRMATION.md) with the same scope, which starts no session and sends no email.

## What a sign-out does

1. In one transaction, the chosen sessions get `revoked_at` and one `session.signed_out` event each is recorded. The row lock means that of two simultaneous sign-outs of one session, one gets 204 and the other 404.
2. From that commit, the device's next request is refused (401) by the per-request check, and its refresh token is refused (`invalid_grant`).
3. After the commit, the session's OpenIddict authorization and tokens are revoked too. If that step failed, the device would still be refused by step 2.

## New-device email

Every new session, whether from a password sign-in or a device chosen at the five-device limit, is announced to the account's confirmed email address once it is committed:

> Your WeCan account was signed in on a new device: iPhone, on 1 January 2027 at 10:00 UTC. If this was you, there is nothing to do. If it was not, open the WeCan app, go to your devices and sign that device out.

- It names only the device kind and the time in UTC, never a network address or location.
- The address is read before the session starts, through the accounts role that already holds it, so a failed lookup leaves nothing half done.
- Sending is one attempt with a 10-second deadline and is never retried. A failure never affects the sign-in. A notice the provider accepted is recorded as `session.new_device_notified`, without the address or device.
- Until sessions are bound to an app installation key (a decision 0003 release blocker), the server cannot recognise a returning device, so each sign-in counts as new. Sign-ins are rare, because refresh keeps a device signed in for up to 90 days.
- Development uses Resend, like the other emails. Production will use Amazon SES.

## Data

No migration. The `wecan_sessions` role already had what sign-out needs (update `revoked_at`, add events). The email lookup uses the existing `wecan_accounts` role. The token server registers the `sessions:manage` scope for the app client at startup.

## Configuration and local testing

Nothing new to configure. Sign in as in [SIGN_IN.md](SIGN_IN.md#configuration-and-local-testing), adding `sessions:manage` to the scope in the address, and redeem the code. Then:

```
curl -H "Authorization: Bearer <access_token>" http://127.0.0.1:5080/api/v1/sessions
curl -X DELETE -H "Authorization: Bearer <access_token>" http://127.0.0.1:5080/api/v1/sessions/others
```

With Resend configured in `.env`, the new-device email arrives at the account's address.

## Rollback

Set `TokenServer:Enabled` to false. The routes then answer 404 to any token allowed past the scope check, because device sessions exist only with the token server.
