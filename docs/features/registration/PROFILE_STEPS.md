# Registration 1D — personal details, username and progress

These five operations extend [OTP verification](REGISTRATION_DESIGN.md#3-proposed-api-contract) and [decision 0003](../../decisions/0003-token-issuance.md#registration-credential). They read or edit one pending registration. Account creation, consents, profile publication and sign-in are separate operations.

## Access and privacy

Send the opaque registration token from verification as a bearer credential over HTTPS. Only the verified applicant may access the linked draft. A registration ID, account JWT, support role or device header grants no access. The token expires after 30 minutes or at the original 24-hour draft deadline, whichever comes first. Re-verification replaces it. Every operation rechecks the credential, and writes lock the draft and token before rechecking the deadlines.

The full name and date of birth remain private. The display name requires an explicit choice. A display name or username with a banned word, or one that looks like the WeCan team, is refused with 400 `name_not_allowed`, by the [same rules](../users/NAME_CHANGES.md#names-that-are-not-allowed) as a later change. No 1D operation publishes a name or sends data to a third party. Show the applicant the proposed public name and handle before completion. Never log credentials, request bodies, generated suggestions or query strings. Configure proxy and application telemetry accordingly and verify redaction at the sink before release. Responses containing draft data use `no-store`.

## Contract

Paths are relative to `/api/v1/registration`. See the [OpenAPI document](../../../contracts/openapi.json) for the request and response types. Examples use synthetic data.

| Operation | Input | Successful result (200) |
| --- | --- | --- |
| GET /progress | No body or query | The first unfinished step, original deadline, saved profile fields and current document references. |
| PUT /personal-details | `{"fullName":"Test Applicant","displayName":"Sky","dateOfBirth":"2000-02-29"}` | `{"savedStep":"personalDetails","nextStep":"username"}`. An existing username is preserved and advances to `consents`. |
| GET /username-availability | One query parameter `username=Sky.Trail` | `{"username":"sky.trail","available":true}` |
| POST /username-suggestions | No body or query | Up to five distinct suggestions from the saved full name. Non-Latin names can receive neutral alternatives. |
| PUT /username | `{"username":"Sky.Trail"}` | `{"username":"sky.trail","nextStep":"consents"}` |

Names are trimmed, normalized to NFC and counted in grapheme clusters. The full name permits 1–150 and the display name 1–50. Age is measured on the UTC date. A leap-day applicant reaches 18 on March 1 in a non-leap year. An underage submission closes this draft permanently without storing the submitted date. The same transaction removes saved details, username, challenges and all draft tokens. The independent send history and idempotency records keep their original deadlines. Use a fresh start and a new idempotency key for a subsequent attempt. Self-declaration cannot prevent someone from reporting a different birthday in a new registration. A future date remains a correctable input error.

All username operations require saved details. Handles use 3–30 ASCII letters, digits, underscores or periods, stored lowercase. Leading, trailing and consecutive periods and reserved words are invalid. Account names and active holds are unavailable. Drafts never reserve a handle. Repeated PUTs replace only the same fields. After a lost response, retry with the same values while the token is valid. A later account claim or hold can cause a conflict. Recheck and claim the name atomically at completion.

### Resuming a draft

Call `GET /progress` after fresh verification or while the existing token is live. The server ignores identity headers and rejects a body or query string. No registration ID, contact, account data, verification code, token or password is returned. Unset profile fields are null. A new draft starts at `personalDetails`. After all three personal fields are saved the next step is `username`. A saved username advances to `consents`. Once terms are accepted and the privacy notice acknowledged, and no newer material version has replaced either, the next step is `complete` (see [COMPLETION.md](COMPLETION.md)).

Example after saving personal details with no policies published yet

```json
{
  "nextStep": "username",
  "draftExpiresAt": "2027-01-02T10:00:00Z",
  "fullName": "Test Applicant",
  "displayName": "Sky",
  "dateOfBirth": "2000-02-29",
  "username": null,
  "documents": []
}
```

The document list contains the latest published version of each registration policy by database publication time, with the greatest UUID breaking ties. Each entry has `documentId`, `documentType`, `version`, `documentUrl` and `requiredAction`. Terms require `accept`, privacy requires `acknowledge`, and marketing has a null required action. Missing documents never imply consent. Publish the required HTTPS documents before enabling consent collection. Recheck the current versions at completion.

### Errors

| Problem | Client action |
| --- | --- |
| 400 `invalid_input` | Correct the request. |
| 400 `age_ineligible` | End this attempt. |
| 401 `verification_required` | Obtain fresh verification. Never send an account token. |
| 409 `step_required` or `username_unavailable` | Complete personal details or choose another name. Prior saves remain intact. |
| 429 `rate_limited` | Respect Retry-After. All five steps share in-process limits of 60 requests per draft per minute and 600 per client address per hour. |
| 500 `server_error` | Use the trace ID for investigation. A lost response does not establish whether a write committed. |

## Rollout and rollback

Apply [007](../../../src/WeCan.Infrastructure/Migrations/007_registration_progress.sql) after the OTP migrations 001–006. The migration creates a filtered view and a restricted function. It does not rewrite tables or modify existing drafts. Review the function owner and inherited grants with the database owner before rollout. Use a trusted, non-login owner with only the necessary table access. Keep the API role separate from the owner. The function uses a fixed search path and schema-qualified objects. Public execution is revoked in the same transaction. The registration role retains no direct draft deletion rights or read access to the underlying document table. For fresh databases use the [registration role script](../../../tools/sql/registration-role.sql). For an existing 1C role, the database owner should review and apply only these additional grants before switching binaries. Keep the profile reader unchanged.

```sql
GRANT SELECT (full_name, display_name, date_of_birth, username),
      UPDATE (full_name, display_name, date_of_birth, username)
    ON wecan.pending_registrations TO wecan_registration;
GRANT SELECT (id, token_verifier, expires_at) ON wecan.registration_tokens TO wecan_registration;
GRANT SELECT (normalized_username) ON wecan.users TO wecan_registration;
GRANT SELECT (username, release_at) ON wecan.username_holds TO wecan_registration;
GRANT SELECT ON wecan.current_registration_documents TO wecan_registration;
GRANT EXECUTE ON FUNCTION wecan.close_ineligible_registration(uuid, uuid, timestamptz) TO wecan_registration;
```

Roll back the binary first and revoke only the added grants after draining requests. Preserve live drafts and their deadlines. A rollback cannot recover a draft removed after an underage declaration. Leave the additional objects in place and repair forward if needed. Run `bash tools/check.sh` with the disposable database to exercise both permission boundaries and the OTP-to-draft flow.

Before launch, verify cleanup of expired drafts, installation binding, moderation and impersonation review, trusted proxy configuration, capacity limits across replicas and telemetry redaction. Physical cleanup and account activation remain outside 1D.
