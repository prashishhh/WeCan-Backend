# Login 2A — token server setup

Step 2A adds WeCan's own authorization server, as decided in [ADR 0003](../../decisions/0003-token-issuance.md). It is the foundation of login. The sign-in page that uses it was added in step 2B, see [SIGN_IN.md](SIGN_IN.md).

## What is on

When `TokenServer:Enabled` is true, the API also serves:

| Path | Purpose |
| --- | --- |
| `/.well-known/openid-configuration` | Discovery: issuer, endpoints and what the server supports |
| `/.well-known/jwks` | The public half of the signing key, so tokens can be checked |
| `/connect/authorize` | Starts a login. A valid request is passed on to the [sign-in page](SIGN_IN.md) |
| `/connect/token` | Exchanges a code or refresh token |

Everything else is refused:

- Only authorization code with PKCE and refresh tokens. No password grant, implicit flow or client credentials.
- PKCE must use S256, named explicitly. OpenIddict's default also allows `plain`, where the challenge is the secret itself; WeCan removes it and refuses a request that omits the method.
- One client, `wecan-app`: public, without a secret, with the exact return addresses from configuration. Unknown clients and unregistered addresses get an error page and are never redirected to.
- Each address may make 300 requests an hour to these paths. The sign-in page adds its own limits.

Token settings follow the decision: 15-minute signed JWT access tokens (type at+jwt), refresh tokens that rotate on every use and expire after 30 days unused, and 2-minute authorization codes. The 90-day absolute limit and the 5-device cap arrive with sessions in 2C ([SESSIONS.md](SESSIONS.md)). The API validates these access tokens itself from step 2D ([ACCOUNT_TOKENS.md](ACCOUNT_TOKENS.md)).

## Configuration

All values are checked at startup; a missing or unsafe value stops the API.

| Setting | Rule |
| --- | --- |
| `TokenServer:Enabled` | `true` to turn the server on. Off by default |
| `TokenServer:Issuer` | HTTPS origin without a path, such as `https://auth.wecan.example/`. Development may use a plain-HTTP loopback address |
| `TokenServer:RedirectUris` | Comma-separated app return addresses: a private-use scheme such as `com.wecan.app:/oauth/callback`, an HTTPS app link, or loopback. No fragments, no plain HTTP to other hosts |
| `TokenServer:SigningKeyPath`, `TokenServer:EncryptionKeyPath` | PEM RSA private keys of at least 3072 bits. The two must differ |
| `Authentication:Audience` | Written into access tokens as the API audience |
| `ConnectionStrings:WeCanTokens`, `ConnectionStrings:WeCanTokenClients` | The two database roles below |

`tools/local-db.sh setup` creates development keys in `.local/token-keys` (private to the machine, never committed) and fills these settings in `.env`. The app's real return address is still a placeholder until the Flutter app's value is confirmed.

## Database

[Migration 011](../../../src/WeCan.Infrastructure/Migrations/011_token_server.sql) adds four `openiddict_*` tables. A check refuses any client that is not public or that has a secret. Two roles from [tokens-role.sql](../../../tools/sql/tokens-role.sql) use them:

- `wecan_tokens` serves requests. It reads clients and scopes but cannot change them, manages authorizations and token entries, and reaches no other table.
- `wecan_token_clients` registers the app client and its scope at startup, from configuration. It cannot read tokens, and it cannot delete. Keeping it separate means a fault in request handling cannot add a return address to the client.

Every server registers the client on start, one at a time under a database lock, with the same definition.

## Logs

OpenIddict writes each request it receives at Information, with the PKCE code verifier in clear. Its log categories are therefore held at Warning, whatever the logging configuration says. A test sends forged secrets and checks that none reaches any log entry.

## Rollout and rollback

Apply migration 011, create both roles with `tokens-role.sql`, provide the keys and settings, then set `TokenServer:Enabled`. To roll back, set it to false: the endpoints disappear and the tables stay. Production needs the managed key store and the auth domain first, both open decisions under ADR 0003.
