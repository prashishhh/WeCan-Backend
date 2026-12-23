# Login 2D — the API accepts WeCan tokens

Step 2D lets the app use the access token from WeCan's own token server on the API, starting with `GET /api/v1/users/me`, as decided in [ADR 0003](../../decisions/0003-token-issuance.md). It builds on the [device sessions](SESSIONS.md) from step 2C. Session management for the person (listing and signing out devices) and the new-device email are in [step 2E](MANAGE_DEVICES.md).

## How a request is checked

1. **Which validator.** The API reads, without trusting it, the issuer named in the bearer token. A token naming the WeCan issuer goes to OpenIddict validation; any other token stays with the external provider's JWT validation, exactly as before. Registration tokens on the seven registration routes keep their own scheme.
2. **The token itself.** OpenIddict validation uses the token server's own keys and issuer, so no discovery request is made. Signature, issuer, audience (`Authentication:Audience`), type `at+jwt` and the 15-minute lifetime must all be right. The lifetime is judged by the server's clock (`TimeProvider`).
3. **The device session.** One indexed database lookup per request confirms the token's session (`sid`) belongs to its account (`sub`), is not signed out or replaced, was used within 30 days, is under 90 days old, and that its token server authorization is still valid. A refresh token replay revokes that authorization, so it ends the access token too.
4. **The operation.** `/users/me` then finds the account by its id, the token's subject, among accounts registered with WeCan (no external issuer), and applies the same rules as for external tokens.

A failure in steps 1 to 3 answers 401 with a Bearer challenge and the usual `unauthenticated` Problem Details, with no private data. Signing a device out therefore takes effect on that device's next request, not when its token expires.

| Condition | Result |
| --- | --- |
| Missing, malformed, tampered, expired, wrong-key, wrong-audience or wrong-type token | 401 |
| Token without a session, for another account's session, or whose session ended | 401 |
| Missing `profile:read` scope or suspended account | 403 |
| Live session, active account | 200 with `id` and `displayName` only |

Account status stays a check of each operation (403), as decision 0003 asks and as it is for external tokens. Refresh is also refused for an inactive account, so such a sign-in ends within 15 minutes at most.

## External provider tokens

Decision 0003 keeps the external-issuer path until a separate decision retires it. With the token server on, an external token still reads its profile by issuer and subject. A token that claims the WeCan issuer is only ever checked with WeCan's keys, so the external provider cannot speak for a WeCan account, and the account lookup by id ignores accounts linked to an external issuer.

## Why not OpenIddict's own entry validation

Decision 0003 names OpenIddict's authorization entry validation. The session lookup above already joins the authorization's status, together with the session's own limits, in a single query on the `wecan_sessions` role. Turning on OpenIddict's check as well would add a second database round trip per request for no extra protection, so it stays off. This is recorded in the decision's implementation notes.

## Configuration and local testing

Nothing new to configure: the token server settings and `ConnectionStrings:WeCanSessions` from earlier steps are enough. After signing in as described in [SIGN_IN.md](SIGN_IN.md#configuration-and-local-testing) and redeeming the code, call:

```
curl -H "Authorization: Bearer <access_token>" http://127.0.0.1:5080/api/v1/users/me
```

## Rollback

Set `TokenServer:Enabled` to false. The API then accepts only the external provider's tokens, as before this step. No table changed.
