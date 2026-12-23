# Registration design for review

**Proposed defaults.** The [requirements](REGISTRATION_REQUIREMENTS.md) record product decisions. This companion fills in the remaining details for review. No routes, infrastructure, spending or schema changes have been deployed.

## Review first

**Confirmed by the owner on 2026-12-21.** The five defaults below are accepted. See [token issuance decision](../../decisions/0003-token-issuance.md).

| Topic | Recommendation | Reason |
| --- | --- | --- |
| Start the draft clock | 24 hours from the first accepted start, or successful social authentication. Never extend on resume. | Predictable expiry, even after resends. |
| Age | Use the server's UTC calendar date. For a 29 February birthday use 1 March in a non-leap year. | Consistent eligibility across devices. Review against launch markets. |
| After completion | Return a confirmation and continue to sign-in through OpenIddict. | A lost completion response cannot leak a reusable login session. Adds a sign-in step. |
| Public identity | Preview the display name and handle together before publishing. | A suggested name can reveal the private full name. |
| Session timing | 15-minute access token, 30 days idle, 90 days absolute. | Avoid frequent prompts while limiting session lifetime. |

### Transactional email

The [requirements](REGISTRATION_REQUIREMENTS.md#4-verification-and-passwords) confirm Resend for development and Amazon SES for production. Keep delivery behind a single application interface with provider-specific adapters in Infrastructure. Select the adapter at startup from the deployment environment. Keep OTP validation, cooldowns and registration behavior independent of the provider.

| Environment | Delivery | Verification before use |
| --- | --- | --- |
| Development | Resend | Use separate development credentials and approved test recipients. Verify the sending domain before sending to other addresses. |
| Automated tests and CI | Local test adapter | Assert the intended message and simulate delivery failures without live credentials or outbound email. |
| Production | Amazon SES | Verify the sender, confirm production access in the selected AWS region and configure spending limits before enabling delivery. |

Staging has no selected provider yet. Require explicit configuration before sending. Never fall back to another environment’s provider or credentials. Keep credentials outside version control and redact OTPs and message bodies from diagnostics.

## 1. Registration journey

Email and phone use start → verify OTP → personal details → username → consent → complete. Collect a password only at completion. Google and Apple join at personal details after verified external authentication. Always derive the next step from server state.

- Use the system browser and authorization code with PKCE S256 for the mobile client. Keep provider credentials server-side. Validate issuer, audience, state, nonce and registered redirects using maintained libraries. Exchange a one-time authorization code through the approved flow. Never put bearer tokens in redirects. See [RFC 8252](https://www.rfc-editor.org/rfc/rfc8252.html).
- Identify a social account by its verified provider identity. Resolve existing links before requesting profile details. For a matching verified contact without a link, require existing-account authentication and explicit linking. Support Apple relay addresses. Missing email must not block social registration.
- For an existing account, offer sign-in or recovery after verification. Do not return the profile, login providers, flags or an account token. Restricted and deletion-pending accounts follow their own policies after authentication.
- For a live draft, offer resume after fresh verification. Return only saved fields needed to continue. Invalidate previous draft credentials on re-verification. Store the credential in protected device storage and bind the session to an installation key with proof of possession. A client-supplied device ID alone is insufficient. Loss of the key requires re-verification.
- Before verification, issue a fresh opaque attempt reference regardless of account state. Do not expose or replace another person's verified draft. Keep pre-verification challenge state separate from saved profile fields. A failed or unsolicited start must not invalidate a verified session.
- After draft expiry, reject access immediately even before physical cleanup. Purge expired drafts and their challenges at least every 15 minutes. A 30-minute token issued with two minutes left on the draft has at most two minutes of usable life.

## 2. Input rules and edge cases

Apply the [agreed name rules](REGISTRATION_REQUIREMENTS.md#3-registration-details-and-consent). The following are proposed implementation details.

- Full name accepts 1–150 visible characters, including single names and Nepali script. Trim outer whitespace and normalize names to NFC. Count user-perceived characters for full and display names. Reject blank, control-only and deceptive invisible input. Preserve legitimate complex-script and emoji sequences. Do not silently truncate a suggested full name longer than the display limit.
- For handles, trim outer whitespace, validate ASCII input and lowercase invariantly. Use the same routine for selection, suggestion, search and uniqueness. Reject case variants of reserved names. Seed the protected list with admin, administrator, official, support, wecan, moderator, security and help. Review impersonation and offensive-name reports manually.
- Generate five distinct available handles from name variants, optional transliteration and neutral suffixes. Fall back to neutral word combinations when the name cannot produce a valid handle. Never use contact details or birth dates. Limit candidate generation, return fewer if exhausted and always allow manual entry. Present suggestions only to the verified applicant.
- Changing a display name never changes the full name. Start edit cooldowns after a successful change, not initial registration or a failed attempt. A previous handle remains unavailable to everyone during its hold. Changes in case alone do not count.
- Date of birth uses ISO calendar format. Reject an invalid or future date and anyone below 18. End ineligible attempts without creating a profile or retaining the submitted date. Do not expose birth dates publicly. Require a reviewed correction process after activation. Self-declaration checks eligibility only. Determine required age assurance before launch.
- Normalize international phone numbers to E.164. Trim email boundaries, normalize the domain and use one consistent Identity lookup rule. Keep the verified delivery spelling. Never remove plus tags or provider-specific dots. Do not trim passwords or silently alter them. Use Identity password hashing, a compromised-password check that does not disclose the password and the approved 15–128 character policy.

## 3. Proposed API contract

All paths below are relative to `/api/v1/registration`. Media types are JSON for success and Problem Details for errors. Use UTC timestamps, opaque references, no-store responses and redacted request logs. A field list describes the wire contract, not a database model.

| Operation and route | Required input | Successful output |
| --- | --- | --- |
| StartRegistration · POST /start | method and exactly one matching email or phoneNumber | 202 · registrationId, maskedDestination, deliveryChannel, nextStep=verifyOtp, otpExpiresInSeconds, resendAvailableInSeconds |
| VerifyRegistrationOtp · POST /verify-otp | registrationId and otp as six digits including leading zeros | 200 · status, nextStep. Only a new or resumed draft receives registrationToken and expiry times. |
| ResendRegistrationOtp · POST /resend-otp | registrationId | 202 · same public envelope as start. Never change the destination through resend. |
| SavePersonalDetails · PUT /personal-details | fullName, displayName, dateOfBirth | 200 · saved step and nextStep |
| CheckUsernameAvailability · GET /username-availability | username query parameter | 200 · normalized username and available boolean. Do not identify its owner or disclose hold reasons. |
| SuggestUsernames · POST /username-suggestions | No body. Use the saved name. | 200 · suggestions array |
| SaveUsername · PUT /username | username | 200 · normalized username and nextStep |
| SaveRegistrationConsents · PUT /consents | decisions array of documentId, version and action | 200 · saved decisions and nextStep. Record timestamps server-side. |
| GetRegistrationProgress · GET /progress | No body | 200 · nextStep, draftExpiresAt, confirmed fields and current document references. No secrets or unrelated account data. |
| CompleteRegistration · POST /complete | password for email or phone only. Empty object for social methods. | 201 · status=active, nextStep=signIn and Location pointing to the current-user resource. No session issued. |

**Authorization.** Start, verify and resend are pre-authentication operations. Apply narrow route-specific policies, throttling and challenge validation. All seven remaining operations require the registration bearer credential. Never accept that credential as an application access token. The server resolves the draft from the credential. Never trust supplied user IDs, verified flags, roles or activation status.

**Integration constraint.** Existing route tests disallow anonymous endpoints. Review a precisely scoped exception for these three entry points with negative tests before implementation. Keep other endpoints protected by default. Follow the [feature template](../../FEATURE_TEMPLATE.md) for operation names, handlers and tests. Do not silently relax the gate. External provider endpoints belong to the identity protocol.

Provide current document IDs, versions, links and required actions in progress before consent. If mandatory terms materially change mid-flow, return to consent before activation. A missing optional marketing choice means no opt-in. Preserve original acceptance times when transferring consent history.

### Example responses

After a successful OTP for a new draft, return a short-lived registration credential. Values below are illustrative.

```json
{
  "status": "verified",
  "nextStep": "personalDetails",
  "registrationToken": "<redacted>",
  "tokenExpiresAt": "2027-01-01T10:32:00Z",
  "draftExpiresAt": "2027-01-02T10:00:00Z"
}
```

For an existing account return `{"status":"accountExists","nextStep":"signIn"}` without a token. For a pending account return `registrationPending` and `resumeRegistration` with a replacement draft credential.

| HTTP status | Example stable codes | Client behavior |
| --- | --- | --- |
| 400 | invalid_input, invalid_or_expired_code, age_ineligible | Correct input or stop an ineligible attempt. Do not disclose account existence. |
| 401 | verification_required | Discard the unusable token and reverify. |
| 403 | wrong_token_purpose | Stop access. Do not retry with the same credential. |
| 409 | step_required, username_unavailable, consent_outdated, identity_conflict | Resolve the specific conflict. Never expose another account. |
| 429 | rate_limited | Honor Retry-After. |
| 503 | delivery_unavailable | Offer retry after the indicated delay or another method. |
| 500 | server_error | Show a generic error and retain the trace ID for support. |

Do not return 202 until delivery is accepted for processing. Never promise receipt. Treat starts and resends uniformly across account states. Lost verification responses require new proof, not reuse of the consumed OTP.

## 4. Persistence and concurrency

Use the [proposed relationships and indexes](REGISTRATION_REQUIREMENTS.md#12-indexes-and-uniqueness--proposed-for-review). Keep PostgreSQL as the source of truth. Avoid a second identity store.

1. Preserve existing UUIDs. Inventory existing issuer and subject pairs before mapping them to trusted external identities. Never infer links from email. Keep the old lookup until both access paths pass regression tests. Preserve displayName without deriving private full names. Do not invent birthdays or mark existing accounts as verified.
2. Map Identity to users and linked logins. Use a stable internal subject for WeCan-issued tokens. Check Identity defaults against case-insensitive handles, optional verified contacts and the agreed password rules. Keep the external identity key unique across accounts.
3. Keep temporary name holds separately from active users. A minimal hold stores the normalized handle and release time. Serialize claims, renames and deletion for the same handle in one PostgreSQL transaction. A unique index on users alone cannot enforce a hold after deletion.
4. Use idempotency keys for start, resend and completion. Bind retries to the operation and initiating context. Do not persist request bodies, codes or passwords for deduplication. Reject conflicting reuse. Repeated identical PUTs must not append duplicate consent events.
5. At completion, lock the draft and recheck expiry, verification, eligibility, current consent versions, contact ownership and the handle. Atomically create the account, profile, links and consent history, then retire the draft and credentials. Roll back all writes on conflict. Send notifications only after commit.
6. If the completion response is lost, never revive a consumed token. A retry with that token requires re-verification and then routes the user to sign-in if creation committed. Never duplicate the account or welcome notification.
7. Preserve audit evidence according to retention rules. Remove credentials, sessions, linked identities and personal profile data at permanent deletion. Keep only justified consent evidence, minimal username holds and independently reviewed enforcement records.

## 5. Operational defaults

| Area | Starting policy for review |
| --- | --- |
| OTP limits | Use rolling 60-minute and 24-hour windows per canonical destination. Enforce the existing five and ten limits across starts and resends. Apply the 60-second cooldown across attempts. |
| Abuse | Start with 10 sends per installation per hour and 30 per IP per hour. Monitor shared-network impact. Keep independent attempt counters across draft cleanup and gate suspicious traffic. |
| Delivery | Daily spend caps must be set by the owner before enabling paid sends. Alert at 50%, 80% and 100%. Stop paid sends at the cap. |
| Session control | Rotate refresh tokens, revoke the affected session on reuse and check live revocation and account status for protected requests. Notify on new devices. Support session listing, single-device logout and logout of all other devices. |
| Sixth device | Issue only a short-lived session-selection credential. Recheck the limit under an account lock, revoke the selected session and admit the replacement atomically. |
| Recovery | Prefer a verified linked method. Use separate single-use recovery challenges. Require fresh sign-in after reset. Notify existing trusted channels of credential changes. |
| Support | Require corroborating evidence of ownership and independent review for overrides. Never accept a public profile, name, birthday or recycled number alone. If safe verification or independent review is unavailable, defer the override. |
| Reactivation | Require recent authentication and explicit confirmation. Only the appropriate review process may lift a suspension or ban. |
| Moderation | Use a warning for minor first incidents, time-limited restrictions for repeat violations and human review for serious or permanent sanctions. Record reason, expiry, reviewer and appeal result. |
| Retention | Keep security events 180 days. Propose removing raw IPs within 7 days unless separately justified. Define consent, appeal and backup retention with the launch-market reviewer before collecting real data. |

Review [OAuth security guidance](https://www.rfc-editor.org/rfc/rfc9700.html), [OpenIddict token storage](https://documentation.openiddict.com/configuration/token-storage) and [OWASP recovery guidance](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html) when implementing and testing these controls.

## 6. Review and implementation order

1. Review the account migration and token responsibilities. Document the decision to host Identity and OpenIddict in the API. Agree on consent publishing, age assurance, support ownership, launch markets and spending limits before production.
2. Implement the smallest end-to-end flow first using Resend for development delivery, a disposable PostgreSQL database and the real authorization policy. Use the local email adapter for automated tests. Verify draft isolation, consent, activation and subsequent GetCurrentUser access.
3. Add WhatsApp, Google and Apple against the same completion path. Test provider outages, cancelled sign-ins, duplicate identities and account linking.
4. Complete session, recovery, deletion and abuse tests. Verify old-client compatibility, migration rollback, telemetry redaction and operational alerts. Run the full [release checklist](../../architecture/release-scorecard.md).

Before sign-off, test exact expiry boundaries, new-device resume, wrong-purpose tokens, underage rejection, Unicode names, reserved handles, concurrent username claims, changed consent versions, duplicate submissions, database outages and simultaneous sixth-device logins. These are planned tests, not evidence of implemented behavior.
