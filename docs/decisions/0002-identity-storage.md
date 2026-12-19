# 0002 — Store registration accounts with ASP.NET Core Identity

Proposed for maintainer review · 2026-12-19 · Owner — backend maintainers

## Scope

The [registration requirements](../features/registration/REGISTRATION_REQUIREMENTS.md) need password storage and multiple sign-in methods under one stable user ID. Use Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.16 with Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4 in Infrastructure. Review these dependencies and lockfiles before merge. Reuse the existing Npgsql data source. Identity owns normalization, hashing and concurrency stamps. PostgreSQL owns uniqueness. A custom store would require maintaining every Identity storage operation. A separate account database would duplicate identifiers and complicate atomic registration.

Keep numbered SQL migrations and the direct profile projection. This requires testing framework mappings against SQL after every upgrade. Do not call EnsureCreated or Migrate at startup. The existing bearer authentication and profile policy remain in force. No sign-in cookies, new routes, external calls or token issuance. OpenIddict needs separate review before activation.

## Storage boundaries

- [002](../../src/WeCan.Infrastructure/Migrations/002_identity.sql) expands users, maps Identity logins, claims and framework tokens, and backfills profiles. The claims key follows Identity's integer convention. Keep provider secrets and authorization tokens out of user_tokens. Old users may lack handles, contacts, full names and birthdays. Never guess them or infer provider links.
- Only issue a new account from a verified completion transaction. No API writer is enabled. Future writes must create profile, account, login links and consents together. New users have no legacy issuer or subject. They cannot use the existing profile lookup until trusted token mapping is implemented. Never match by email. Treat any non-active status or legacy suspension as denial.
- [003](../../src/WeCan.Infrastructure/Migrations/003_registration.sql) adds draft, verification, session, consent, hold and audit storage. Proposed numeric values in ascending order from 1 are email, phone, Google, Apple for methods, registration, recovery, contact change for purposes, and accept, acknowledge, decline, withdraw for consent actions. Account status follows AccountStatus. Add matching enums before writing these records.
- Draft destination means a canonical contact or a verified provider subject. Store only keyed verifiers for codes and destination keys. Define key management, rate limits independent of draft deletion and cleanup jobs before enabling OTPs.
- Require append-only consent permissions. Resolve evidence retention before deleting accounts. Unlink session references from audit events in the same transaction before purging sessions. Keep the audit history according to the retention policy. Do not deploy test grants.
- [004](../../src/WeCan.Infrastructure/Migrations/004_account_integrity.sql) fills missing security and concurrency stamps independently. A migrated account may keep a null handle only while its existing row still lacks one. Once assigned, a handle cannot be cleared. Never create placeholder public names.
- AccountStatus and the read decision belong to Domain. The SQL reader retrieves the status and legacy suspension separately. The old suspension flag can veto access. Unknown statuses deny access.

## Registration transaction

Keep drafts outside users. Use Account.ForRegistration only in a verified completion transaction. Identity can save intermediate rows before completion. Do not publish a result, token or side effect until commit succeeds. A deferred constraint checks the final account, available handle, adult profile on the UTC date, confirmed contact with password or external login, terms acceptance and privacy acknowledgement. A rejection rolls back dependent rows. Dispose the failed unit of work. Never retry its tracked entities.

These checks cover stored facts at account creation. The future application operation must verify actual identity proof, validate personal details, recheck eligibility, serialize name holds and document publication, transfer consent decisions with original timestamps, and consume the draft atomically. Do not trust flags supplied by clients. Use document types terms and privacy with actions 1 and 2 respectively. Grant registration writers only SELECT on published documents and SELECT and INSERT on consent and audit history. Use a separate retention role. Session admission and cleanup belong to their respective workflows.

## Password screening

Count 15–128 Unicode scalar values, including spaces, without trimming. Identity handles salted password storage. For new or changed passwords the offline blocklist uses exact UTF-8 SHA-256 digests only for local membership checks. Set Identity__PasswordBlocklistPath to an operator-managed read-only file with one 64-character hexadecimal digest per line. Supply an approved, bounded list of common and compromised values outside source control. Validate provenance, size and freshness before rollout. Replace atomically and restart to refresh the in-memory set. Missing configuration or an empty list rejects password writes. An unreadable configured file or malformed line stops startup. No production corpus is bundled. Tests use one synthetic entry.

## Rollout and rollback

1. Back up and rehearse on an isolated copy. Pause provisioning, profile and status writes. Review the table lock and full backfill on representative volume. Split large backfills into batches before deployment if necessary. The five-second lock timeout limits lock acquisition only.
2. Supersede the broad table grant in decision 0001. Replace all non-owner table grants before 002. For an old binary grant SELECT only on id, issuer, subject, display_name and is_suspended. Check inherited privileges and default grants separately. Never use the database owner as the runtime role.
3. Apply 002, 003 and 004 in order once with the migration role. Check profile counts, UUIDs, names and suspension parity. Grant the profile reader schema USAGE, SELECT on users (id, issuer, subject, status, is_suspended) and user_profiles (user_id, display_name). Run the API regression cases before retiring old reader grants.
4. Retain legacy display_name and is_suspended for rollback. Keep legacy provisioning and status edits paused during the transition. Migration 004 refuses unexpected intermediate users or mismatched copies. Resolve these manually before retrying. Status and user_profiles.display_name are authoritative. Triggers copy updates to legacy fields and reject independent conflicting edits. Review retirement separately after the rollback window. No legacy data is removed here.
5. On failure keep writes paused. Roll back the binary with its scoped grants while legacy values remain current. Preserve committed tables and repair forward. Test fixtures and the writer role belong only to the disposable cluster.
