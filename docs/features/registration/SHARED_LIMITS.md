# Registration 1F-2 — shared limits, trusted proxies and installation ids

## Shared limits

The per-server limits stay exactly as they were. On top of them, start, resend and verify now also count requests in PostgreSQL, so every API server shares one count:

| Limit | Routes | Partition | Budget |
| --- | --- | --- | --- |
| `registration-send-address` | start, resend | client address | 30 per hour |
| `registration-verify-address` | verify-otp | client address | 60 per hour |
| `registration-start-installation` | start | `X-Installation-Id`, when sent | 10 per hour |

A window starts with the first counted request of a partition and uses the database clock. The client address and installation id are stored only as keyed verifiers in `rate_limit_counters`, never as text. The `wecan_limits` role can only count in that table. The cleanup job removes finished windows. A refused request gets 429 `rate_limited` with `Retry-After`; the log line names the limit only.

The shared check runs before model validation, so malformed requests are counted too. The per-server limiter still runs first and bounds the database work one client can cause.

## Trusted proxies

Limits and logs use the connection's client address. Behind a load balancer that address is the balancer's, unless the balancer is trusted to report the real one in `X-Forwarded-For`.

- `ForwardedHeaders:KnownProxies`: comma-separated proxy addresses.
- `ForwardedHeaders:KnownNetworks`: comma-separated networks in CIDR form.
- `ForwardedHeaders:ForwardLimit`: trusted hops, 1 by default, at most 5 (for example 2 for a CDN in front of a load balancer).

With nothing configured, no forwarded header is believed at all, not even from loopback. The ASP.NET Core middleware trusts every sender when its lists are empty, so the API does not add it in that case. Invalid entries stop startup. Configure these once the hosting provider is chosen.

## Installation id

`X-Installation-Id` is an optional header on `POST /start`: a random UUID the app creates once per installation and keeps. It is an abuse signal, not a device identity. Anyone can send any value or none, so it only adds a limit and never replaces the address limits.

- Missing: no installation limit; the address limits still apply.
- Well-formed (`xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`, not all zeros): counted, 10 starts per hour.
- Malformed: 400 `invalid_input`.

**Contract change:** this is additive. Existing app builds keep working because the header is optional. No Flutter source was available to check, so the header is not required yet. Making it required later is a breaking change for older app versions and needs a minimum supported app version first. Real device binding of the registration token remains a Phase 6 item.

## Rollout

Apply [010](../../../src/WeCan.Infrastructure/Migrations/010_shared_rate_limits.sql) after 009, create `wecan_limits` with [limits-role.sql](../../../tools/sql/limits-role.sql), add the new cleanup grant from [cleanup-role.sql](../../../tools/sql/cleanup-role.sql), and set `ConnectionStrings:WeCanLimits`. The API refuses to start without it. All servers must use the same `Registration:VerificationKey`, which they already need for codes and tokens.

Each server opens one small connection pool per database role, twelve with the token server on. Set `Maximum Pool Size` in each connection string so the total across all servers stays below the database's `max_connections`.
