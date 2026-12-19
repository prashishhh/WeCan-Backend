# WeCan registration requirements

**Status — Product decisions recorded. Database and API design pending review.**

This document covers registration and the account behavior that affects it. It does not authorize implementation. Review the database design with the product owner before writing migrations or feature code. Agree on API contracts before implementation. Items in section 9 remain open.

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
| Full name | Required as a single field. Do not require separate first and last names. |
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

## 4. Verification and passwords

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

## 8. Acceptance scenarios for implementation

| Scenario | Expected result |
| --- | --- |
| A person completes any of the four methods with valid details | Exactly one active account. No band, marketing subscription or extra phone requirement. |
| Person turns 18 today versus tomorrow | Eligible today in the first case. Reject the second case, as well as a future birth date. |
| Two people choose the same available username | Only one claims it. The other can edit and retry. |
| A code expires, is replaced, is reused or receives five wrong attempts | It cannot verify the identity. Repeated requests respect both hourly and daily limits. |
| Email or phone password has 14, 15, 128 or 129 characters | Reject 14 and 129. Accept 15 and 128 if other checks pass. |
| A pending user returns on another device or after expiry | Require fresh proof on the new device. After expiry start over and retain no expired draft. |
| A social sign-in reports an existing email | No automatic merge. Require proof of both identities for linking. |
| Required acknowledgement missing versus marketing declined | Block activation only for the missing mandatory acknowledgement. |
| Five devices are active and a band is paired | The band takes no session slot. A sixth login cannot create a sixth active device. |
| User resets a password or requests deletion | Revoke existing sessions. For deletion, hide immediately and require explicit cancellation within 30 days. |

## 9. Open decisions before implementation

The following proposals are **not finalized**. Do not treat example values as requirements.

- **Identity and storage** — The [current migration](../../../src/WeCan.Infrastructure/Migrations/001_users.sql) gives each user one issuer and subject pair. Decide how Identity, OpenIddict and the existing profile share a stable ID and support multiple identities. Preserve existing profile access. Review the [original storage decision](../../decisions/0001-profile-storage.md). Decide how full name relates to the existing display name.
- **Username policy** — Confirm permitted scripts and punctuation, length, normalization, reserved names, rename cooldown and previous-name reservation. The earlier 3–30 character range and 30-day rename and reservation periods were suggestions.
- **Timing and verification** — Define the age cutoff time zone, leap-day handling, acceptable age evidence, when the 24-hour registration clock starts, same-device resumption proof, rate-limit windows, budget thresholds and email delivery provider.
- **Sessions** — Review suggested 15-minute access tokens, 30-day refresh inactivity and 90-day maximum sessions. Confirm session listing, remote logout, new-device notices and whether the sixth device prompts the user to revoke another session.
- **Recovery and lifecycle** — Define support evidence and approvals, reactivation rules, retention and identifier reuse after deletion. Review consent wording and retention for launch markets.
- **Delivery** — Review the database design first. Then agree on API contracts, anti-abuse behavior, recovery flows, deployment responsibilities and the first implementation slice. Hosting remains open.
