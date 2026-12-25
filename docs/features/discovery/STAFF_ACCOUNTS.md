# Discovery D10, part 1 — staff accounts and sign-in

This part gives WeCan's team its own accounts, sign-in and record of actions. Part 2, [report review](REPORT_REVIEW.md), adds the work itself: the waiting list and actions on content and accounts. It follows section 14 of the [requirements](DISCOVERY_REQUIREMENTS.md), decisions C21, C22, C36 and C37, and [decision 0006](../../decisions/0006-staff-sign-in.md).

The dashboard website does not exist yet. It gets its own repository and uses these routes.

## Operations

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| OpenStaffInvitation | `POST /api/v1/staff/invitations/open` `{"token"}` | Holder of the link | 200 name, email, role, authenticator secret |
| AcceptStaffInvitation | `POST /api/v1/staff/invitations/accept` `{"token", "password", "code"}` | Holder of the link | 204 |
| SignInStaff | `POST /api/v1/staff/sessions` `{"email", "password", "code"}` | Anyone with the three parts | 200 `{"token", "expiresAt"}` |
| GetCurrentStaff | `GET /api/v1/staff/sessions/current` | Staff and managers | 200 `{"member", "confirmedUntil"}` |
| ConfirmStaffIdentity | `POST /api/v1/staff/sessions/current/confirmation` `{"code"}` | Staff and managers | 200 `{"confirmedUntil"}` |
| SignOutStaff | `DELETE /api/v1/staff/sessions/current` | Staff and managers | 204 |
| ListStaff | `GET /api/v1/staff/members` | Managers | 200 `{"items": [member]}` |
| InviteStaff | `POST /api/v1/staff/members` `{"email", "name", "role", "reason", "username"}`, or `"hasNoAccount": true` instead of `username` | Managers | 201 `{"member", "emailSent"}` |
| ResetStaffSignIn | `POST /api/v1/staff/members/{staffId}/sign-in-reset` `{"reason"}` | Managers | 200 `{"member", "emailSent"}` |
| CloseStaffAccount | `POST /api/v1/staff/members/{staffId}/closure` `{"reason"}` | Managers | 204 |

A **member** holds `staffId`, `name`, `email`, `role`, `status`, `username`, `appAccount` (`linked`, `none` or `unknown`), `createdAt` and `closedAt`.

## Two roles

| | Staff | Manager |
| --- | --- | --- |
| Check photos and listings, handle reports, hide content, warn, suspend and lift a suspension | Yes | Yes |
| Ban, and handle cases about a member of the team or their connections | No | Yes |
| Invite, reset and close staff accounts | No | Yes |

The first two rows are described in [report review](REPORT_REVIEW.md); [photos](PHOTOS.md#the-check-by-staff) have their own page, and [listings](OPPORTUNITIES.md#the-check-by-staff) theirs. A role is changed by closing the account and inviting the person again, so the record shows who had which role when.

## Joining the team

1. A manager invites the person with a reason. The person gets an email with a link that works once, for 48 hours.
2. The link opens the dashboard with the secret after a `#`. Browsers never send that part to a server, so it stays out of access logs. The dashboard sends it in the body of a request.
3. The page shows a QR code for an authenticator app such as Google Authenticator. Loading the page again shows the same code.
4. The person chooses a password under the rules of the app (15 to 128 characters, not a leaked one) and enters the first code.
5. The person signs in with address, password and a new code.

The manager always answers one question: which WeCan account is the person's own? Cases about that account or its connections then go to [somebody else](REPORT_REVIEW.md#who-may-decide-about-whom). The manager enters the username, or says that there is none (`hasNoAccount`). An invitation with neither or both is refused. `unknown` marks a member who was added before the question existed, or whose linked account is gone. The API cannot check an answer of "none", so the manager asks the person, and the list of the team shows it to every manager.

## The first manager

Nobody can invite before a manager exists, so the first one is created on the server:

```bash
create-manager --email <address> --name "<name>" --username <username>     # as an argument of the API program
bash tools/run-local.sh create-manager --email <address> --name "<name>" --username <username>     # on a developer's computer
```

`--username` is the manager's own WeCan account. A manager without one is created with `--no-account true` instead. A new link for the same manager keeps the answer that is stored.

The command prints the link once and starts no web server. It refuses while another manager can sign in. For the only manager's own address it ends the old sign-in and gives a new link, which is the way back after a lost phone. Two managers are safer than one: the second can help without access to the server.

## Sessions

- A session ends after 30 minutes without a request, and after 8 hours at the latest.
- Closing or resetting an account signs it out on the next request.
- Inviting, resetting and closing need an authenticator code from the last 10 minutes. Without one they answer 403 `confirmation_required`, and the dashboard asks for a code. Signing in counts.
- A code works once, for signing in or for confirming.

## Limits

| What | Limit | Counted |
| --- | --- | --- |
| Sign-in attempts | 20 per network address and 10 per email address in 15 minutes | Across all servers, right or wrong, also for unknown addresses |
| Opening and using invitations | 20 per network address in 15 minutes | Across all servers |
| Wrong confirmation codes | 5 per session in 15 minutes | Across all servers |
| Other staff requests | 300 a minute per member | Per server |

A dashboard that signs people in from its own server must pass on the person's address through a [trusted proxy](../../../.env.example), or the whole team shares one count.

## Errors

| Status and `code` | When |
| --- | --- |
| 400 `invalid_input` with `field` | A field of an invitation or a reason is missing or not usable |
| 400 `invalid_or_expired_invitation` | The link is unknown, used, replaced or older than 48 hours |
| 400 `invalid_code` | The authenticator code is wrong or was used |
| 400 `password_too_short`, `password_too_long`, `password_blocked` | The new password breaks a rule |
| 401 `invalid_credentials` | Address, password or code is wrong; the answer never says which |
| 401 `unauthenticated` | No live staff session, also for every token of the app |
| 403 `confirmation_required` | A sensitive action needs a new code |
| 409 `already_staff`, `own_account` | The address or person is on the team already; managers cannot close themselves |

## Record of actions

`wecan.staff_actions` holds who did what to whom, when and why. Invitations, resets and closures always have a reason. Setups and sign-ins are recorded too. The database refuses every change and deletion, also from the owner of the table, and the role `wecan_staff` can add to the record but not read it. [Report review](REPORT_REVIEW.md) adds the decisions about people, content and banned words, and lets managers read the record.

## Data

Migration `027_staff_accounts.sql` only adds tables, and `050_manager_switches.sql` the answer that a member has no WeCan account.

| Data | Purpose | Kept until |
| --- | --- | --- |
| Staff account: name, address, role, linked WeCan account | Signing in, and naming who acted | For good, because the record of actions names it |
| Password hash | Signing in | Reset or closed |
| Authenticator secret, encrypted (AES-256-GCM, bound to the account) | Checking codes | Reset or closed |
| Invitation and session, as keyed verifiers | Joining and staying signed in | 30 days after they end |
| Staff actions | Showing who decided what | For good |

Logs never contain an address, password, code, secret, link or reason.

## Database role

The new role `wecan_staff` in [tools/sql/staff-role.sql](../../../tools/sql/staff-role.sql) reaches the four staff tables and, of the app's accounts, only the username. It cannot delete a staff account, change an address or a role, or read or change the record. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this, and that no other role reaches the staff tables.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 027, creates the role and adds `ConnectionStrings__WeCanStaff` and `Staff__DashboardUrl` to `.env` without changing other values. Create a manager with the command above and copy the part of the link after the `#` into the Postman variable `staffInvitation`. The collection's folder "16. Staff accounts" then plays the authenticator app by itself.

## Later

- Passkeys for staff, once the dashboard website has its address (decision 0006).
- The owner names the first staff member and the manager before launch.
