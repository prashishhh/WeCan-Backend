# 0006 — Give staff their own accounts and sessions

Separate staff accounts, invitations by email, a first manager from the server and an authenticator code at every sign-in were agreed by the owner on 2026-12-23. How the session works is proposed with step D10 and accepted when its pull request is merged · Owner — backend maintainers

## Context

Staff read reports, look at photos and suspend accounts. The dashboard is a website of its own (decision C21 of the [requirements](../features/discovery/DISCOVERY_REQUIREMENTS.md)), and the [roadmap](../ROADMAP.md#admin-dashboard-and-5e-deferred-built-last) asks for separate accounts, short sessions and a record of every action. It suggested a second client on the token server of [decision 0003](0003-token-issuance.md). That server signs in the people in `wecan.users`: its device limit, five-device page, password reset, Google and Apple buttons and 90-day refresh tokens all belong to them.

## Decision

1. **Tables of their own.** `staff_accounts`, `staff_invitations` and `staff_sessions` share nothing with app accounts. An app account can be linked to a staff account, only to keep cases about that person away from them.
2. **An opaque bearer, checked in the database on every request.** 32 random bytes, stored as a keyed verifier. It ends after 30 minutes without a request and after 8 hours at the latest. Signing out, resetting or closing an account works on the next request.
3. **Its own authentication scheme.** Staff routes ask only the staff scheme, so an app token can never open one, whatever scopes it has. A staff bearer means nothing to the routes of the app.
4. **Three parts in one request.** Address, password and a code from an authenticator app (TOTP, RFC 6238). One answer covers every mistake, so nobody learns that a password was right. Each code works once.
5. **A new code for sensitive actions.** Managing the team, and later banning, needs a code from the last 10 minutes.
6. **No forgot-password page.** A manager checks who asks and sends a new invitation. Access to an email inbox alone never opens a staff account.
7. **The first manager comes from a server command.** It refuses once another manager can sign in. For the only manager's own address it gives a new invitation, which is the way back after a lost phone.

## Alternatives

| Option | Why not now |
| --- | --- |
| A staff client on the token server | One mistake in a scope or a client setting would let an app account into the dashboard. Every special case of the app's sign-in would need a second path. |
| Staff as app accounts with a role | A stolen app password would be a step towards the dashboard, and closing a staff account would touch a person's private account. |
| A sign-in service such as Google Workspace or Auth0 | Works well for larger teams. It costs money each month, sends staff data to another provider, and the team starts with one person (C36). |
| Passkeys only | Stronger against copied sign-in pages. They are tied to the website's address, and the website does not exist yet. |

## Tradeoffs

- **A code can be phished.** A copied sign-in page could pass a password and a code on within 30 seconds. The [coding standard](../CODING_STANDARD.md) asks for phishing-resistant sign-in for administrators, so passkeys follow once the dashboard has its address, and limiting access to an office network or VPN is open until then. This is an accepted exception until launch, not a permanent one.
- **Each request reads the database.** The team is small, and immediate sign-out matters more.
- **The dashboard must keep the bearer safe.** It belongs in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie set by the dashboard's own server, never in browser storage. The API allows no other website to call it (no CORS).
- **Losing `Registration:VerificationKey`** makes the encrypted authenticator secrets unreadable. Every member then needs a new invitation, starting with the server command.

## Rollout

Migration 027 only adds tables. The new role `wecan_staff` and the settings `ConnectionStrings:WeCanStaff` and `Staff:DashboardUrl` are required while the token server is on. Create the first manager with [`create-manager`](../features/discovery/STAFF_ACCOUNTS.md#the-first-manager) after the first deployment.

## Rollback

Return to the previous API version. The new tables stay unused. The record of staff actions must be kept.
