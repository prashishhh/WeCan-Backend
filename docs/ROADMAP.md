# Roadmap and deferred work

This page lists the work that is planned but not built yet, so that nothing agreed is lost between phases. Each item names the reason it waits. Phase numbers follow the registration phase plan. Remove an item when the pull request that delivers it merges.

## Phase 5: account lifecycle

| Step | Scope | State |
| --- | --- | --- |
| 5A | Delete account: 30-day cancel window, sessions revoked, contacts released and username held 90 days at completion, Apple token revocation ([ACCOUNT_DELETION.md](features/users/ACCOUNT_DELETION.md)) | Built and merged |
| 5A | Apple server-to-server notifications (consent revoked, Apple ID deleted) | Built and merged |
| 5B | Deactivate and reactivate: every device signed out, nothing deleted, explicit reactivation at sign-in ([ACCOUNT_DEACTIVATION.md](features/users/ACCOUNT_DEACTIVATION.md)) | Built and merged |
| 5C | Display name change every 14 days, username change every 30 days with a 30-day hold on the old name ([NAME_CHANGES.md](features/users/NAME_CHANGES.md)) | Built and merged |
| 5D | Set a password on an account made with Google or Apple, so that its provider can be removed ([ADD_PASSWORD.md](features/login/ADD_PASSWORD.md)) | Built and merged |
| 5E | Suspend, ban, appeals and support recovery | Suspend, ban and lift are built with [Discovery step D10](features/discovery/REPORT_REVIEW.md). [Appeals and the account page](features/users/ACCOUNT_PAGE.md) are built with the corrections of Module 2, and so is [recognizing a banned person who returns](features/discovery/RETURN_AFTER_BAN.md), off until a lawyer confirmed it. Support recovery is **deferred** to the admin work below. |

## Module 2: Discovery

Requirements and design approved by the owner on 2026-12-24. **The backend is complete and on `main` since 2026-12-25**: all sixteen steps, the nine corrections of the [review](features/discovery/MODULE_2_REVIEW.md) and the two of the independent review. Every feature is switched off, and nothing is deployed. What is still needed before launch is in the [readiness page](features/discovery/MODULE_2_LAUNCH_READINESS.md#9-before-the-public-launch). The owner decided on 2026-12-24 that all seven features launch together in the first public release: People, WE CAN NOW, Activities, Events, Communities, Places and Opportunities. The client's phases 1A, 1B and 1C order the internal work only.

| Page | State |
| --- | --- |
| [Requirements](features/discovery/DISCOVERY_REQUIREMENTS.md) | Approved. The owner's decisions are in [section 2](features/discovery/DISCOVERY_REQUIREMENTS.md#2-confirmed-decisions). |
| [User journeys](features/discovery/DISCOVERY_JOURNEYS.md) | Approved |
| [Design and build order](features/discovery/DISCOVERY_DESIGN.md#7-build-order), steps D1 to D16 | Approved, built and merged |

The work is built in six phases. None of them is a public release on its own.

| Phase | Delivers | Steps |
| --- | --- | --- |
| 1 Foundation | Discovery profile, block and report, feature switches and saved items | D1, D2, D5 |
| 2 Contact | Connection requests, notifications and chat | D3, D4 |
| 3 Staff and photos | Staff sign-in and checks, then photos | D10, D6 |
| 4 Meeting people | People, WE CAN NOW and Activities | D7, D8, D9 |
| 5 Groups, places and opportunities | Communities, Events, Places and Opportunities | D11, D12, D13, D14 |
| 6 Finish and launch | Home, search, My Discovery, phone notifications and launch checks | D15, D16 |

Public launch waits for all seven. It also needs staff checks and report review, so the admin dashboard below must be ready before launch (owner, 2026-12-24). Its staff checks are built first, in step D10.

## Fitness band

Plan approved by the owner on 2026-12-28. The backend is built first and stays switched off. The app part is built in the app's own repository once a sample band is there.

| Step | Scope | State |
| --- | --- | --- |
| 1 | [Permission, connection and deletion](features/band/BAND.md) | Built, switched off |
| 2 | [Steps and heart rate](features/band/BAND.md#saving-readings), and one day of them | Built, switched off |
| 3 | Sleep and workouts | Planned |
| 4 | Totals of days and weeks, removal of detail after 12 months, reminder after 3 days without readings | Planned |
| 5 | Fitness circles: small private groups with a leaderboard | Planned |

## Admin dashboard and 5E (deferred, built last)

"Last" means the last large part before launch, not after it. The staff checks that Discovery needs come first, and statistics follow.

Agreed direction, to be planned in detail when the work starts:

- **Website, not the mobile app.** A separate web app in its own repository (for example Next.js), using this backend. Admin code never ships inside the public app, and the dashboard changes without App Store review.
- **Separate staff accounts.** Staff accounts are kept apart from app users. There is no public registration: staff are invited by email and set a password from the invite. The first admin is created with a one-time server command.
- **Admin sign-in.** Built with step D10: [staff accounts](features/discovery/STAFF_ACCOUNTS.md) with sessions of their own instead of a client on the token server ([decision 0006](decisions/0006-staff-sign-in.md)). An authenticator code (or passkey) is always required; short sessions; roles such as support and admin with the least access each needs. Access can be limited to an office network or VPN before launch.
- **Audit.** Every admin action records who, when and a required reason.
- **5E operations.** Built with step D10: [search and view an account; suspend for a period, ban permanently and lift either](features/discovery/REPORT_REVIEW.md). [Appeals](features/users/ACCOUNT_PAGE.md#appeals) are built too. Still to build: support-assisted recovery with identity checks. Restrictions survive deletion, and a ban is [recognized at a new sign-up](features/discovery/RETURN_AFTER_BAN.md) once the owner switches that on; a recycled phone number alone never applies an old ban (REGISTRATION_REQUIREMENTS.md section 7).
- **Statistics.** Users, sign-ups per day or week, sign-up methods and active devices, as totals without personal data; sales and revenue once payments exist. Refreshed every few minutes or pushed live (for example SignalR).

The account status check that blocks suspended and banned accounts at sign-in and on every request is already in place.

## Waiting on the Flutter app

- Linking Google or Apple from the app's settings screen without a sign-in ([PROVIDER_LINKING.md](features/login/PROVIDER_LINKING.md)).
- Push notifications (FCM) for "new device" and "password changed" alerts to phone accounts, which have no email. The sending exists since step D15 ([PHONE_ALERTS.md](features/discovery/PHONE_ALERTS.md)). These two kinds need alerts that are not part of Discovery and reach a phone after it was signed out.
- The real app redirect address (placeholder `com.wecan.app:/oauth/callback`).
- Installation binding for the registration token and for new-device detection, and a minimum app version before the installation header becomes required.

## Waiting on accounts and services

- **Google:** client ID and secret in `.env` for real testing ([GOOGLE_SIGN_IN.md](features/login/GOOGLE_SIGN_IN.md)).
- **Apple:** Apple Developer Program for the company (needs a D-U-N-S number and can take weeks, so enroll a few weeks before submission); real Apple testing needs HTTPS on a real domain; register the sending domain for Apple's private email relay ([APPLE_SIGN_IN.md](features/login/APPLE_SIGN_IN.md)).
- **WhatsApp:** Meta test number for real delivery testing, then the production number and business verification ([WHATSAPP.md](features/registration/WHATSAPP.md)).

## Left over from earlier phases

Items the earlier steps named as "before launch" or "later", collected here from their pages.

| From | Item | Source |
| --- | --- | --- |
| 1A–1E | An approved production password blocklist (development uses a small local list) | [COMPLETION.md](features/registration/COMPLETION.md) |
| 1E | A procedure to publish new terms and privacy versions, with its lock, and the real documents (development uses placeholders) | [COMPLETION.md](features/registration/COMPLETION.md) |
| 1D | Moderation and impersonation review of usernames and display names | [PROFILE_STEPS.md](features/registration/PROFILE_STEPS.md) |
| 1D, 1F | Before launch, verify: cleanup of expired drafts, trusted proxy configuration, capacity limits across replicas and telemetry redaction | [PROFILE_STEPS.md](features/registration/PROFILE_STEPS.md), [SHARED_LIMITS.md](features/registration/SHARED_LIMITS.md) |
| 1F | Make the `X-Installation-Id` header required, after a minimum supported app version exists (breaking change for older builds) | [SHARED_LIMITS.md](features/registration/SHARED_LIMITS.md) |
| D16 | Independent security review, named staff, documents, accounts for photos and phone alerts, first import of places | [LAUNCH_CHECKS.md](features/discovery/LAUNCH_CHECKS.md#before-launch) |
| 1F, 2A | Set `Maximum Pool Size` per connection string so that all servers together stay under the database's `max_connections` | [SHARED_LIMITS.md](features/registration/SHARED_LIMITS.md) |
| 2E | Every sign-in counts as a new device until installation binding exists, so the new-device email is sent on each sign-in | [MANAGE_DEVICES.md](features/login/MANAGE_DEVICES.md) |
| 3A | WhatsApp: the budget alerts at 50%, 80% and 100% are log entries (event ids 4101, 4102); route them to monitoring that notifies someone, and check the real Nepal rate before launch | [WHATSAPP.md](features/registration/WHATSAPP.md), [decision 0004](decisions/0004-whatsapp-delivery.md) |
| 4A | Google: production redirect address on the final auth domain, app published "In production", the official Google "G" mark on the button, and a WeCan page when Google is unreachable (OpenIddict shows its own short error today) | [GOOGLE_SIGN_IN.md](features/login/GOOGLE_SIGN_IN.md) |
| 4B | Apple: production Return URL on the final auth domain, the key in the production secret store, and the Apple logo on the button | [APPLE_SIGN_IN.md](features/login/APPLE_SIGN_IN.md) |
| Housekeeping | Delete old local branches on the Mac (`feature/registration-identity`, `feature/start-registration` and merged feature branches) | — |

## Before launch (Phase 6)

Module 1 (registration, login and account lifecycle, Phases 1 to 5D) is complete in code. Phase 6 is mostly setup for going live, done a few weeks before launch, because it depends on the final hosting. These slow items start early, alongside the next module:

- Apple Developer Program enrollment for the company (D-U-N-S number first).
- Amazon SES production access request (AWS reviews it).
- Buying the domain for the API, the `auth.` subdomain and email sending.
- Drafting the terms and privacy documents.

The rest of Phase 6:

- Amazon SES for production email, with spending limits.
- Hosting, a managed key store for signing keys, and the `auth.` subdomain.
- Age assurance method, launch countries, published terms and privacy documents.
- Retention: security events 180 days, raw IP addresses removed within 7 days.
- Release scorecard ([release-scorecard.md](architecture/release-scorecard.md)), OWASP ASVS Level 2 check, independent security review, and restore, rollback and token revocation drills.
