# Registration 1E — consents and account creation

These two operations finish email registration after [personal details and username](PROFILE_STEPS.md). They use the same registration token, policy, rate limits and `no-store` responses as 1D. Paths are relative to `/api/v1/registration`. See the [OpenAPI document](../../../contracts/openapi.json) for the types. Examples use synthetic data.

| Operation | Input | Successful result |
| --- | --- | --- |
| PUT /consents | `{"decisions":[{"documentId":"…","version":"1","action":"accept"}, …]}` | 200 with the saved decisions, each with the server's `recordedAt`, and `"nextStep":"complete"`. |
| POST /complete | `{"password":"…"}`, or `{}` for a Google or Apple sign-up | 201 `{"status":"active","nextStep":"signIn"}` with `Location: /api/v1/users/me`. No session or token is issued. |

## Consents

Read the offered documents from `GET /progress`. Send every decision each time: the request replaces the draft's set.

- Terms: `accept`. Required.
- Privacy notice: `acknowledge`. Required.
- Marketing: `accept` or `decline`. Optional. Leaving it out means no opt-in and removes an earlier one.

The client never sends a time, flag or account identifier; unknown fields are rejected. Nothing is pre-ticked or assumed on the applicant's behalf. A repeated identical decision keeps its first `recordedAt`, so retries are safe. Times come from the database clock, the same clock the account trigger compares them with.

A decision stays valid until a newer **material** version of the same document is published. A non-material update does not invalidate it. This is the rule `check_new_registration` (migration 004) applies, so a saved set and the final check never disagree. Scheduled versions and unrelated policies are unknown to registration and return `invalid_input`.

## Completion

The request runs in one transaction on the dedicated `wecan_accounts` role, the only role that may create accounts:

1. Lock the draft and its token, then recheck both deadlines.
2. Recheck every step: personal details, username, and current terms and privacy decisions.
3. Take a per-username advisory lock, then refuse an active hold or an existing account with the same email.
4. Create the account through ASP.NET Identity on the same connection: password length 15–128, the blocklist, hashing and duplicate checks. A Google or Apple sign-up ([GOOGLE_SIGN_IN.md](../login/GOOGLE_SIGN_IN.md)) gets no password; its provider's verified address, if any, becomes the confirmed email, and a `user_logins` row links the provider identity in the same transaction. Whether a password belongs is decided by the stored draft, never by the request.
5. Insert the profile and copy the decisions, with their original times, into `user_consents`.
6. Delete the draft. Its tokens, codes and decisions go with it, so the token can never be used again.
7. Commit. The deferred account trigger checks the whole account at this point.

The welcome email is sent only after the commit. A failed or slow email never undoes the account and is not retried.

### Repeats and lost responses

There is no `Idempotency-Key` on completion. The draft lock and the deleted token already make it safe: of several concurrent or repeated submissions exactly one creates the account and the others receive 401 `verification_required`. After a lost response, verifying the same address again returns `accountExists` with `nextStep: signIn`. An idempotency record would have to keep the consumed token's result alive, which the token design forbids.

### Locks other writers must respect

- **Usernames:** `pg_advisory_xact_lock(hashtextextended('wecan:username:' || username, 0))`. Any future code that creates a username hold or renames an account must take the same lock.
- **Document publication:** completion takes `wecan:consent-publication` in shared mode. Publishing a material terms or privacy version must take it exclusively, so a version cannot appear between the consent check and the commit. If that is ever skipped, the trigger still refuses the account and the API reports `consent_outdated`.

## Errors

| Status and code | Meaning |
| --- | --- |
| 400 `invalid_input` | Malformed body, unknown field, query string, unknown or scheduled document, wrong version, disallowed action, duplicate document or a required decision missing. |
| 400 `password_too_short` / `password_too_long` / `password_blocked` | The password is missing, under 15 or over 128 characters, or is on the blocklist. The draft is kept. |
| 400 `password_not_accepted` | A password was sent for a Google or Apple sign-up, which signs in through its provider. The draft is kept. |
| 401 `verification_required` | The token is missing, expired, replaced or already used. |
| 409 `step_required` | An earlier step is not saved. Read `GET /progress`. |
| 409 `consent_outdated` | A newer material version was published. Read the documents again and ask for a fresh decision. |
| 409 `username_unavailable` | The name was taken or held after it was saved. Choose another with `PUT /username`. |
| 409 `identity_conflict` | An account with this email, or linked to this Google or Apple identity, appeared meanwhile. Sign in instead. |
| 409 `review_required` | A verified contact belonged to a banned person, and a manager has to look at it. `reviewStatus` says where that stands. See [RETURN_AFTER_BAN.md](../discovery/RETURN_AFTER_BAN.md). Never sent while that is off, as it is by default. |
| 503 `consent_unavailable` | Terms or privacy is not published. An operator must publish both. |
| 429 `rate_limited` / 500 `server_error` | As in 1D. A 500 never leaves a partial account. |

## Rollout and rollback

Apply [008](../../../src/WeCan.Infrastructure/Migrations/008_registration_consents.sql) after 007. It adds the draft consent table and a filtered view of document versions; it changes no existing rows. Run the [account-creation role script](../../../tools/sql/accounts-role.sql) and the updated [registration role script](../../../tools/sql/registration-role.sql) for fresh databases. For existing roles, the database owner reviews and applies only these grants:

```sql
GRANT SELECT, INSERT, UPDATE, DELETE ON wecan.pending_registration_consents TO wecan_registration;
GRANT SELECT ON wecan.registration_document_versions TO wecan_registration;
-- Plus every grant in tools/sql/accounts-role.sql for the new wecan_accounts login.
```

Configure `ConnectionStrings:WeCanAccounts` and `Identity:PasswordBlocklistPath` from the secret store. The API refuses to start without either. Roll back the binary first; leave the table and view in place. Accounts already created stay valid.

Before launch: an approved production password blocklist, the publication procedure with its lock, SES for the welcome email, and the 1D launch items.
