# WeCan registration requirements

**Status — Product decisions recorded. Design defaults confirmed by the owner on 2026-12-21. Token issuance is recorded in [decision 0003](../../decisions/0003-token-issuance.md).**

This document covers registration and the account behavior that affects it. It does not authorize implementation. Review the database design with the product owner before writing migrations or feature code. Agree on API contracts before implementation. See [Registration design](REGISTRATION_DESIGN.md) for recommended defaults and section 14 for review priorities.

Use the [coding standard](../../CODING_STANDARD.md), [feature template](../../FEATURE_TEMPLATE.md) and [GetCurrentUser reference](../../get-current-user.md) alongside this document. If an example conflicts with a product decision, flag the difference before proceeding.

## 1. Scope and architecture

A person can join WeCan, build social connections and use fitness features without owning a band. Pairing a WeCan band later must preserve the same account, connections and history. Registration does not collect fitness measurements or require a device.

- Flutter and Dart client, ASP.NET Core on .NET 10, PostgreSQL and Docker. Start with a modular monolith following Clean Architecture. Keep identity in the same deployment initially. Hosting remains undecided.
- Use ASP.NET Core Identity for account and credential management and OpenIddict for OAuth and OpenID Connect. Integrate Google and Apple as external sign-in methods. Record the backend's token issuance and recovery responsibilities in an architecture decision before implementation, as required by the coding standard.
- Prefer a simple implementation with control over user data and low recurring costs. Add services or infrastructure when measured demand warrants them. Choosing the stack does not mean the registration feature is installed or configured.

## 2. Registration and sign-in

| Method | First registration | Subsequent sign-in |
| --- | --- | --- |
| Google | Authenticate with Google | Google |
| Apple | Authenticate with Apple | Apple |
| Email | Verify email by OTP and create a password | Email and password |
| Phone | Verify phone by OTP delivered through WhatsApp and create a password | Phone number and password |

WhatsApp is only a delivery channel. It is not a fifth sign-in provider. There is no SMS fallback. If WhatsApp is unavailable, offer email, Google or Apple. Phone verification is mandatory only for phone registration. Google and Apple sign-up do not require a WeCan password. Passkeys are excluded.

### User journey

1. Choose a method and verify control of the identity. Resolve whether it is already linked before creating an account.
2. For an existing identity, direct the person to the existing account or pending registration. Never silently reactivate, duplicate or merge accounts.
3. For a new account, collect the required details, credential where applicable and mandatory acknowledgements. Let the person review and edit the username.
4. Recheck eligibility, identity ownership, consent and uniqueness at completion. Activate only once. If a username has become unavailable, let the person choose another without losing valid progress.
5. Offer onboarding separately. Skipping optional steps must not block activation.

## 3. Registration details and consent

| Detail | Requirement |
| --- | --- |
| Full name | Required as a single field and private by default. Do not require separate first and last names. |
| Display name | Separate public-facing name. Suggest the full name privately and let the person confirm or edit it before publication. Never automatically publish the full name as a fallback. |
| Username | Required and unique. Suggest available options based on the full name. Permit manual input and editing. Check availability while editing and enforce uniqueness at completion. |
| Date of birth | Required. Reject future dates and applicants under 18. Store the birth date and calculate age on the server. Keep it private by default and restrict later changes. |
| Email, phone and password | Required according to the selected method in section 2. |
| Profile picture and gender | Optional. |
| Interests, location preferences, height, weight, fitness goals and band connection | Defer to onboarding or feature use. |

Do not preselect consent controls. Record the decision, timestamp and applicable document version. Preserve consent history and let users withdraw optional permissions through settings.

| Decision | When | Effect |
| --- | --- | --- |
| Accept terms and acknowledge the privacy policy | Registration | Both required. Distinguish acceptance from acknowledgement in the record. |
| Marketing communications | Registration or settings | Optional opt-in, separate from mandatory terms. |
| Fitness and health data processing | Fitness onboarding | Separate consent before processing. |
| Location access | When needed | Optional permission. |
| Wearable data collection | Band pairing | Separate consent before collection. |

### Confirmed name rules

| Rule | Display name | Username |
| --- | --- | --- |
| Length | 1–50 characters | 3–30 characters |
| Characters | Unicode, including Nepali, spaces and emojis | English letters, digits, underscores and periods only. No leading, trailing or consecutive periods. |
| Uniqueness | Duplicates allowed | Case-insensitive unique value stored in lowercase |
| Restrictions | Restrict offensive names and impersonation | Protect reserved names including admin, support, wecan and official |
| Changes | Once every 14 days | Once every 30 days. Reserve the previous username for 30 days after a rename. |

Suggest five available username options based on the full name. Let users edit before completion. Recheck availability when claiming the name. The 30-day rename hold is separate from the 90-day hold after permanent account deletion.

## 4. Verification and passwords

**Confirmed email providers.** Use Resend for development and Amazon Simple Email Service (Amazon SES) for production. This applies to transactional email, including registration codes, password recovery and account security notices. Phone verification remains WhatsApp-only. Automated tests use a local test adapter with no external delivery. Staging remains undecided.

Apply the same configurable backend OTP limits to email and phone verification. Enforce limits on the server across requests. These are launch settings.

| Rule | Value |
| --- | --- |
| Code length and lifetime | 6 digits, 5 minutes |
| Resend cooldown | 60 seconds |
| Incorrect attempts | 5 per challenge, then invalidate the challenge |
| Requests per destination | 5 per hour and 10 per day. Count resends. |
| Replacement and use | Resending invalidates the earlier code. Successful verification consumes the code immediately. |
| Storage and diagnostics | Protect codes at rest. Never persist plaintext codes or log them. |
| Abuse and costs | Apply additional IP and device limits. Enforce a daily messaging budget and send spending alerts. |

Bind each challenge to its purpose, destination and registration or recovery attempt. A registration code must not authorize a password reset. Resending must not reset destination limits.

**Passwords** must be 15–128 characters. Permit spaces and Unicode. Do not require particular character combinations. Reject common and known compromised passwords. Provide a strength indicator and support password managers, paste and autofill. Never store plaintext passwords. Rate-limit login attempts. Require a change after compromise, without routine forced expiration.

## 5. Pending registration and activation

**Multi-step registration with automatic saving.** Verify identity before collecting profile details. After each validated step, automatically save the minimum progress needed to resume in the backend draft. Only confirm a save after it succeeds. On return, verify the right to resume before showing saved details and continue at the first unfinished step. Never save passwords or OTP values as form progress. Recheck username availability and all activation requirements at completion.

Retain incomplete registration for **24 hours** in PendingRegistration. Allow resumption during that window. Reverify identity on a different device. The five-minute OTP lifetime does not extend to 24 hours. Pending registrations grant no account access and reserve no username. Automatically remove expired pending data.

Activation requires a verified identity, age of at least 18, all required fields, a secured unique username, a password for email or phone sign-up, terms acceptance and privacy acknowledgement. Concurrent submissions or retries must not create duplicate accounts or duplicate side effects.

## 6. Account linking and recovery

- One account may have multiple verified sign-in methods. A verified email address or phone number cannot belong to two accounts. Preserve the same internal user ID and history when adding methods.
- Matching email addresses alone never authorize linking. Require recent authentication to the existing account and proof of control of the new identity. Prevent removal of the last usable sign-in method unless a replacement is verified.
- For forgotten passwords, verify the registered email by email OTP or registered phone by WhatsApp OTP. After reset, revoke existing sessions and require fresh sign-in.
- Google and Apple credential recovery belongs to the respective provider. If a sign-in method becomes unavailable, offer a previously linked method. If all methods are lost, provide a documented support recovery process with identity verification, audit records and safeguards against impersonation.
- Avoid exposing account existence through unauthenticated registration or recovery responses.

## 7. Sessions and account lifecycle

Maintain secure sessions across app launches. Allow **five active signed-in devices per account**. Paired fitness bands do not count. Apply the coding standard's refresh-token protections. Session timing and the sixth-device experience are listed separately below.

| State | Meaning |
| --- | --- |
| PendingRegistration | Incomplete, no account access. |
| Active | Registration complete and normal access allowed. |
| Suspended | WeCan temporarily restricts access. |
| Deactivated | User temporarily disables the account. |
| PendingDeletion | Hidden immediately, existing sessions revoked and username reserved for the recovery period. |
| Deleted | Deletion completed. Personal data removed or anonymized, subject to documented retention obligations. |
| Banned | WeCan permanently restricts the account. |

Allow **30 days** to cancel deletion after the request. Require reauthentication and explicit cancellation. Signing in alone must never cancel deletion. After the window closes, complete deletion or anonymization. These are product states and do not prescribe a database layout.

**Username reuse after deletion.** Keep the username unavailable throughout recovery and for **90 additional days from completed permanent deletion**. This hold does not extend account recovery. If deletion is cancelled, the account keeps its name and no additional hold starts. Apply the hold to username suggestions, registration and renames. After expiry the name becomes eligible under normal availability rules.

**Email and phone reuse after deletion.** Keep verified contacts assigned during the 30-day recovery window. Release them immediately upon completed permanent deletion, including when the old account is anonymized. The username hold does not apply to contacts. Require fresh verification of each reused contact. A new registration receives a new user UUID and no previous account data or linked identities. Active restrictions follow the policy below.

**Suspensions, bans and appeals.** Match restrictions to violation severity. Use temporary suspensions for time-limited restrictions and reserve permanent bans for serious violations. Deleting an account does not cancel an active restriction on re-registration. Provide a manual appeal reviewed by a person. Document the reason, decision and appeal outcome, and limit retention of enforcement records. A matching phone number alone cannot establish that the applicant is the banned person. Provide a review path for legitimate new holders of recycled numbers without exposing the previous account.

## 8. Acceptance scenarios for implementation

| Scenario | Expected result |
| --- | --- |
| The destination is new, registered or has a live draft | Start and resend do not disclose which case applies. Invalid or expired codes never reveal the next step. |
| A valid registration OTP is submitted | Route to registration, sign-in or recovery, or an offer to resume as appropriate. Issue no authenticated account session from this step. |
| A person completes any of the four methods with valid details | Exactly one active account. No band, marketing subscription or extra phone requirement. |
| Person turns 18 today versus tomorrow | Eligible today in the first case. Reject the second case, as well as a future birth date. |
| Two people choose the same available username | Only one claims it. The other can edit and retry. |
| A code expires, is replaced, is reused or receives five wrong attempts | It cannot verify the identity. Repeated requests respect both hourly and daily limits. |
| Email or phone password has 14, 15, 128 or 129 characters | Reject 14 and 129. Accept 15 and 128 if other checks pass. |
| A registration token reaches 30 minutes while the draft is live | Require re-verification before restoring progress. Keep the original draft deadline. |
| A token is presented for a different draft, a normal API route, or after completion or draft expiry | Deny access without disclosing saved data. |
| Display name contains Nepali characters, spaces or emoji | Accept 1–50 characters, subject to moderation. A duplicate name is allowed. |
| A user requests Admin, .alice, ab, alice..smith or a 31-character handle | Reject. Treat Alice and alice as the same username. |
| Someone attempts a second edit during cooldown | Enforce 14 days for display name and 30 days for username. Keep the previous handle unavailable until its 30-day rename hold expires. |
| A user chooses a display name different from their full name | Public profiles show the chosen display name. Changing either name does not silently overwrite the other. |
| A user closes the app after a confirmed save and returns within 24 hours | After resume verification, restore completed steps and continue at the first unfinished step. Do not restore passwords or OTP values. |
| A step fails to save | Keep the last confirmed progress and allow a retry without creating a duplicate registration. |
| A pending user returns on another device or after expiry | Require fresh proof on the new device. After expiry start over and retain no expired draft. |
| A social sign-in reports an existing email | No automatic merge. Require proof of both identities for linking. |
| Required acknowledgement missing versus marketing declined | Block activation only for the missing mandatory acknowledgement. |
| Five devices are active and a band is paired | The band takes no session slot. The user must select a session to revoke before the sixth device gets normal access. |
| User resets a password or requests deletion | Revoke existing sessions. For deletion, hide immediately and require explicit cancellation within 30 days. |
| A restricted person deletes an account and attempts to register again | Apply the active restriction unless it has expired or been overturned. |
| A new holder verifies a recycled number associated with a ban | Do not automatically apply the previous holder’s ban. Allow manual review without disclosing previous account details. |
| Someone registers with an unrestricted previous account’s email or phone number | Prevent reuse while deletion is pending. After permanent deletion, allow immediate registration with fresh verification, a new UUID and no access to the previous account’s data. |
| A deleted username is requested | Reject before 90 days have elapsed since permanent deletion. At expiry allow a claim if otherwise available. |

## 9. Database decisions from the registration review

These are agreed responsibilities. Exact columns, types, framework mappings and migrations remain under review.

| PostgreSQL table | Responsibility |
| --- | --- |
| `users` | Account and authentication. Allow one email and one phone number per account, each optional according to method. Store only verified contacts. Each verified email and phone number must be unique across accounts. |
| `user_profiles` | Separate one-to-one record for personal and social details. |
| `user_logins` | Link at most one Google and one Apple identity per account. Each provider and external identifier pair belongs to only one account. |
| `pending_registrations` | Keep drafts separate for 24 hours. Create the permanent account and remove the draft atomically. |
| `verification_challenges` | Share PostgreSQL storage across verification purposes. Keep purposes isolated. No Redis dependency at launch. |
| `user_sessions` | Track device sessions without duplicating OpenIddict token material. |
| `consent_documents` | Version documents and record whether a change is material and requires renewed acceptance. |
| `user_consents` | Append decisions by user and document version, preserving history within retention limits. |
| `user_security_events` | Audit significant registration, login, OTP, recovery, linking, session and account changes. |

**Sixth device.** After authentication, allow only the session management needed to select an existing device to sign out. Revoke the selected session before granting normal access. Cancellation must leave existing sessions intact. Enforce the cap during concurrent attempts.

**Terms updates.** Require renewed acceptance for material changes. Notify users about minor updates without blocking continued use. Keep privacy acknowledgement and optional consent distinct.

**Security events.** Retain events for 180 days from occurrence and schedule automatic purging. This period applies to security events only. Minimize sensitive metadata and define shorter retention for raw IP addresses where collected. Never log passwords, OTPs, tokens or sensitive request bodies. Review retention and deletion obligations before launch.

## 10. Database conventions — agreed

Apply these conventions to new WeCan backend tables. Preserve existing identifiers and review framework mappings before changing keys.

| Area | Convention |
| --- | --- |
| Names | Plural snake_case tables and snake_case columns. Use descriptive foreign keys such as user_id and session_id. Use is_active or is_verified for boolean flags. |
| Keys | Use UUID v7 for new independent identifiers. Reuse the parent key for shared-key dependents. Retain meaningful composite keys where required by the framework. |
| Time | Use TIMESTAMPTZ for instants and UTC in the application. Use DATE for calendar dates such as birth dates. |
| Money | Use NUMERIC and an explicit currency code. Choose precision and rounding per use case. |
| Status | Map SMALLINT to C# enums with explicit stable values. Do not renumber stored values. |
| Changes | Use version-controlled forward migrations. Preserve existing data and test upgrades. |
| Deletion | Choose deletion, anonymization or retention by relationship and data policy. Review each foreign key's deletion behavior. |

## 11. Account storage and normalization

**Confirmed.** Map ASP.NET Core Identity to one unified `wecan.users` account table. Keep the existing UUID stable and use it for profile, session and login relationships. Keep `user_profiles` separate. Infrastructure owns framework-specific persistence. The Domain remains independent of Identity. Do not create a parallel identity account table.

### Proposed relationship details

Aim for third normal form. Keep each fact in one authoritative place. Repeated activity belongs in related rows. Do not store calculated age, a duplicate suspension flag alongside account status, or a second copy of a password hash or token.

| Parent | Related records per parent | Proposed rule |
| --- | --- | --- |
| users | One user_profiles row per active account | Use user_profiles.user_id as both primary key and foreign key. Create both rows atomically. The key alone prevents duplicates but cannot ensure every account has a profile. |
| users | Zero to two user_logins at launch | Map Identity external logins here. Enforce unique provider plus provider key, and unique user plus provider. Email and phone stay on the account. |
| users | Zero to many user_sessions | Keep revoked and expired records according to retention. Enforce the five-active-device limit transactionally, including concurrent logins. Leave token material to OpenIddict. |
| users and consent_documents | Each has zero to many user_consents | One event references one account and one immutable document version. Allow multiple actions for the same pair, including withdrawal. |
| pending_registrations or users | Zero to many verification_challenges | Each challenge belongs to exactly one draft or one existing account. Bind purpose and destination to the challenge. Remove draft challenges with the draft. Keep abuse limits independent of draft deletion. |
| users and optionally user_sessions | Zero to many user_security_events | Allow events without a known account or session. When both are known they must match. Preserve required audit history without retaining unnecessary identifiers. |

A pending registration can exist before a permanent account. Treat PendingRegistration as a workflow state. On completion, create the account, profile, applicable identity links and consent events in one transaction and remove the draft. Do not carry a permanent foreign key back to the deleted draft.

Keep one stable WeCan user UUID across sign-in methods. Distinguish the subject in a WeCan-issued token from Google's or Apple's external identifier. Review the existing issuer and subject mapping and preserve GetCurrentUser behavior before changing storage. Avoid duplicate user or token stores. See [Identity model](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/customize-identity-model?view=aspnetcore-10.0) and [OpenIddict token storage](https://documentation.openiddict.com/configuration/token-storage).

## 12. Indexes and uniqueness — proposed for review

Keep primary keys and unique constraints as the source of database-enforced uniqueness. Review generated Identity and OpenIddict mappings before adding indexes. Do not repeat an index already covered by an equivalent key. Retain the existing issuer and subject constraint while the profile read depends on it.

| Table | Candidate key or index | Purpose |
| --- | --- | --- |
| users | Required unique normalized_username | One case-insensitive handle. Enforce the recovery reservation and subsequent 90-day hold even if the user row is removed. |
| users | Unique nullable normalized_email and separate unique nullable phone_number in canonical international form | Keep unverified registration and replacement contacts outside the account until proven. Multiple accounts may lack either value. |
| user_profiles | Primary key and foreign key on user_id | At most one profile per user. |
| user_logins | Identity composite primary key (login_provider, provider_key) and unique (user_id, login_provider) | One owner per provider identity and one login per provider per user. |
| consent_documents | Unique (document_type, version) | One record per version, subject to review if translations are stored separately. |
| pending_registrations | Index (expires_at) | Purge drafts. Do not reserve handles for drafts. |
| verification_challenges | Index (expires_at) and lookup indexes on the relevant owner and purpose | Cleanup and challenge replacement. Require exactly one owner. Retain separate rate-limit evidence when challenges expire. |
| user_sessions | Index (user_id, expires_at) for rows where revoked_at is null | Find unrevoked sessions and check expiry at request time. Serialize session admission per account to enforce the five-device cap. |
| user_consents | Index (user_id, consent_document_id, recorded_at DESC) | Retrieve history. Repeated decisions must remain possible. |
| user_security_events | Index (user_id, created_at DESC) and index (created_at) | Account history and global retention cleanup. |

**Confirmed contact policy.** Pending registrations do not reserve an email or phone number. Write a contact to `users` only after verification and successful registration. Do not treat an unverified social provider email as verified or auto-link accounts by email. For changes, retain the existing contact for login and recovery until the replacement is verified and the unique update succeeds atomically. If verification expires or another account claims the contact first, keep the old contact unchanged.

For concurrent claims of the same handle, contact or provider identity, test that only one transaction succeeds and the other leaves no partial account. Test absent contacts, case variants, equivalent phone formats and repeated consent events. Check query plans against representative data before adding speculative indexes.

## 13. Registration API — separate endpoints per step

**Confirmed structure.** Use a dedicated operation for each step under `/api/v1/registration`. Each operation has its own validation and tests. These are planned routes. Request and response schemas, access policies, error codes and retry behavior still need review.

| Method | Relative path | Responsibility |
| --- | --- | --- |
| POST | `/start` | Initiate verification through email or WhatsApp for the supplied email or phone number, subject to the same abuse limits regardless of account status. |
| POST | `/verify-otp` | Verify control of the destination, consume the challenge and return the permitted next step. |
| POST | `/resend-otp` | Replace the challenge subject to the cooldown and request limits. |
| PUT | `/personal-details` | Validate full name and birth date, enforce the age rule and save the chosen display name separately. |
| GET | `/username-availability` | Check a candidate without reserving it. |
| POST | `/username-suggestions` | Suggest available, editable usernames based on the full name. |
| PUT | `/username` | Save the selected candidate without reserving it. |
| PUT | `/consents` | Record decisions for the applicable document versions. A retry must not duplicate a decision. |
| GET | `/progress` | After checking permission to resume, return safe saved fields and the next unfinished step. |
| POST | `/complete` | Accept the password for email or phone only, recheck activation requirements and create the account once. |

Google and Apple use external authentication and join the verified flow without a WeCan OTP or password. Never accept a client assertion that identity verification has succeeded. Enforce prerequisites on the server even when a client calls steps out of order. A draft identifier alone must not grant access to saved data. Do not save passwords in intermediate steps or return them in progress responses.

### Account discovery — verify ownership first

For email and phone registration, send a code for eligible requests whether the destination is new, already registered or associated with an incomplete registration. Before verification, keep status codes, response fields, messages and resend behavior consistent across these cases. Do not reveal whether an account or draft exists through errors, timing differences or duplicate-contact messages.

After successful verification, resolve the next step on the server under the account lifecycle rules.

- **Existing account** — Direct the person to sign-in or recovery. A registration OTP alone does not sign them in, reset a password, link accounts or restore access.
- **Incomplete registration** — Offer to resume an unexpired draft after verifying resume authorization. Do not expose saved details beforehand.
- **New registration** — Continue to personal details. Do not revive expired progress or create a duplicate account.

### Temporary registration token — confirmed

After verifying identity for a new or resumable registration, issue a bearer token scoped to that draft for 30 minutes from issuance. Do not issue a registration token to an existing account directed to sign-in or recovery. A registration ID alone grants no access to saved progress.

- Require the token for protected registration steps. Reject it on normal application endpoints and for other drafts.
- On the same device, resume with a valid token. Require fresh identity verification if it expires or is missing, or when switching devices. Re-verification can issue a new token for a live draft without extending its original 24-hour deadline.
- Invalidate registration access immediately upon completion or draft expiry, even if the token has time remaining. The five-minute OTP lifetime remains independent.

## 14. Review priorities before implementation

The [registration design](REGISTRATION_DESIGN.md) proposes defaults for the remaining decisions. Review them before coding. Do not infer approval of the design from approval of the naming rules.

1. Review the [existing schema](../../../src/WeCan.Infrastructure/Migrations/001_users.sql), [profile storage decision](../../decisions/0001-profile-storage.md), unified Identity migration, username holds and enforcement of verified contacts.
2. Review the API payloads and error cases, access policies for pre-authentication operations, session timing, age calculation, recovery safeguards and sign-in after completion.
3. Before production, confirm launch countries, compliance review, operational roles, provider credentials, monitoring, retention obligations and actual spending limits. Hosting remains undecided.
