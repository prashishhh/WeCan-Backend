# 0001 — Read profiles from PostgreSQL

Proposed for backend maintainer review · 2026-12-19 · Owner role — backend maintainers

The project owner selected PostgreSQL. The reference uses Npgsql 10.0.4 and one parameterized lookup. An EF Core mapping would add a second abstraction for this small projection. Revisit the persistence choice when aggregate writes or migrations warrant more tooling. Npgsql is confined to Infrastructure and test tooling. Review the package and license before merge.

The [initial migration](../../src/WeCan.Infrastructure/Migrations/001_users.sql) creates a new wecan schema and a unique, case-sensitive issuer and subject pair. Keep the UUID stable. Do not link by email. The first version has one identity per account. Additional sign-in providers require an explicit linking model. Provisioning and account recovery are separate work.

## Rollout

1. Review schema ownership, identifier lengths, retention and rollback with the database owner. Target an empty schema on a supported PostgreSQL release. Apply the numbered SQL files in order once with an authorized migration role. Never run test fixtures against shared environments.
2. Grant the API role schema USAGE and table SELECT only. Configure ConnectionStrings__WeCan through secret management. TCP connections use VerifyFull and need trusted certificates. Restrict socket access to trusted local accounts.
3. Configure Authentication__Authority and Authentication__Audience for the issuer and API. Require [JWT access-token types](https://www.rfc-editor.org/rfc/rfc9068.html#section-4) at+jwt or application/at+jwt, stable string iss and sub, and a space-delimited profile:read scope granted to end users only. Reject provider configurations that reuse this authorization for machine credentials. Verify discovery, key rollover, revocation and live claim semantics with the chosen provider.
4. Provision approved accounts outside the read endpoint. Validate isolation in staging. Roll back the API deployment first if needed. Preserve any populated tables. Repair schema issues with a forward migration after backup and review.
