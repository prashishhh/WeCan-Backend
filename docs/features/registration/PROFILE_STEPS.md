# Registration 1D — personal details and username

These four operations extend [OTP verification](REGISTRATION_DESIGN.md#3-proposed-api-contract) and [decision 0003](../../decisions/0003-token-issuance.md#registration-credential). They edit a pending registration. Account creation, consents, profile publication and sign-in are separate operations.

## Access and privacy

Send the opaque registration token from verification as a bearer credential over HTTPS. Only the verified applicant may access the linked draft. A registration ID, account JWT, support role or device header grants no access. The token expires after 30 minutes or at the original 24-hour draft deadline, whichever comes first. Re-verification replaces it. Every operation rechecks the credential, and writes lock the draft and token before rechecking the deadlines.

The full name and date of birth remain private. The display name requires an explicit choice. No 1D operation publishes a name or sends data to a third party. Show the applicant the proposed public name and handle before completion. Never log credentials, request bodies, generated suggestions or query strings. Configure proxy and application telemetry accordingly and verify redaction at the sink before release. Responses containing draft data use `no-store`.

## Contract

Paths are relative to `/api/v1/registration`. See the [OpenAPI document](../../../contracts/openapi.json) for the request and response types. Examples use synthetic data.

| Operation | Input | Successful result (200) |
| --- | --- | --- |
| PUT /personal-details | `{"fullName":"Test Applicant","displayName":"Sky","dateOfBirth":"2000-02-29"}` | `{"savedStep":"personalDetails","nextStep":"username"}`. An existing username is preserved and advances to `consents`. |
| GET /username-availability | One query parameter `username=Sky.Trail` | `{"username":"sky.trail","available":true}` |
| POST /username-suggestions | No body or query | Up to five distinct suggestions from the saved full name. Non-Latin names can receive neutral alternatives. |
| PUT /username | `{"username":"Sky.Trail"}` | `{"username":"sky.trail","nextStep":"consents"}` |

Names are trimmed, normalized to NFC and counted in grapheme clusters. The full name permits 1–150 and the display name 1–50. Age is measured on the UTC date. A leap-day applicant reaches 18 on March 1 in a non-leap year. An underage submission revokes this credential without storing the submitted date. A future date is a correctable input error.

All username operations require saved details. Handles use 3–30 ASCII letters, digits, underscores or periods, stored lowercase. Leading, trailing and consecutive periods and reserved words are invalid. Account names and active holds are unavailable. Drafts never reserve a handle. Repeated PUTs replace only the same fields. After a lost response, retry with the same values while the token is valid. A later account claim or hold can cause a conflict. Recheck and claim the name atomically at completion.

| Problem | Client action |
| --- | --- |
| 400 `invalid_input` | Correct the request. |
| 400 `age_ineligible` | End this attempt. |
| 401 `verification_required` | Obtain fresh verification. Never send an account token. |
| 409 `step_required` or `username_unavailable` | Complete personal details or choose another name. Prior saves remain intact. |
| 429 `rate_limited` | Respect Retry-After. All four steps share in-process limits of 60 requests per draft per minute and 600 per client address per hour. |
| 500 `server_error` | Use the trace ID for investigation. A lost response does not establish whether a write committed. |

## Rollout and rollback

Use migrations 001–006 from the OTP flow. No new table, backfill, key or dependency is needed. For fresh databases use the [registration role script](../../../tools/sql/registration-role.sql). For an existing 1C role, the database owner should review and apply only these additional grants before switching binaries. Keep the profile reader unchanged.

```sql
GRANT SELECT (full_name, display_name, date_of_birth, username),
      UPDATE (full_name, display_name, date_of_birth, username)
    ON wecan.pending_registrations TO wecan_registration;
GRANT SELECT (id, token_verifier, expires_at) ON wecan.registration_tokens TO wecan_registration;
GRANT SELECT (normalized_username) ON wecan.users TO wecan_registration;
GRANT SELECT (username, release_at) ON wecan.username_holds TO wecan_registration;
```

Roll back the binary first and revoke only the added grants after draining requests. Preserve draft data and the original expiry times. Run `bash tools/check.sh` with the disposable database to exercise both permission boundaries and the OTP-to-draft flow.

Before launch, verify cleanup of expired drafts, installation binding, moderation and impersonation review, trusted proxy configuration, capacity limits across replicas and telemetry redaction. Physical cleanup and account activation remain outside 1D.
