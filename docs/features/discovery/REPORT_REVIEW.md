# Discovery D10, part 2 — report review and actions on accounts

This part gives the team its work: one waiting list, the review of reports, warnings, suspensions, bans and the list of banned words. It follows section 14 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C21, C22, C23, C36 and C37. Signing in, the two roles and the record of actions are described in [staff accounts](STAFF_ACCOUNTS.md).

## Operations

Every route needs a live staff session. "Manager" routes refuse other staff.

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| ListReviewQueue | `GET /api/v1/staff/queue` | Staff | 200 `{"items", "waiting", "forOthers"}` |
| GetReportCase | `GET /api/v1/staff/reports/{caseId}` | Staff | 200 the case with its reports |
| DismissReportCase | `POST /api/v1/staff/reports/{caseId}/dismissal` `{"reportCount", "reason"}` | Staff | 204 |
| RemoveReportedContent | `POST /api/v1/staff/reports/{caseId}/content-removal` `{"rule", "reason"}` | Staff | 204 |
| FindAccount | `POST /api/v1/staff/accounts/search` `{"query"}` | Staff | 200 `{"account"}` |
| ReviewAccount | `GET /api/v1/staff/accounts/{userId}` | Staff | 200 profile, restriction, past cases and actions |
| WarnAccount | `POST /api/v1/staff/accounts/{userId}/warnings` `{"rule", "reason", "caseId"}` | Staff | 204 |
| SuspendAccount | `POST /api/v1/staff/accounts/{userId}/suspension` `{"days", "rule", "reason", "caseId"}` | Staff | 204 |
| LiftAccountRestriction | `POST /api/v1/staff/accounts/{userId}/restriction-lift` `{"reason"}` | Staff; a manager for a ban | 204 |
| BanAccount | `POST /api/v1/staff/accounts/{userId}/ban` `{"rule", "reason", "caseId"}` | Manager, with a recent code | 204 |
| ListStaffActions | `GET /api/v1/staff/actions` | Manager | 200 a [page](SAFETY.md#lists-in-pages) of the record |
| ListBannedWords | `GET /api/v1/staff/banned-words` | Staff | 200 `{"items"}` |
| AddBannedWord | `POST /api/v1/staff/banned-words` `{"word", "language", "reason"}` | Staff | 204 |
| RemoveBannedWord | `POST /api/v1/staff/banned-words/removal` `{"word", "language", "reason"}` | Staff | 204 |
| GetAccountNotice | `GET /api/v1/account/notices/{noticeId}` | The person, in the app (`discovery:use`) | 200 what was decided |

`reason` is always required, is for the team only, and joins the record. `rule` is the rule that was broken: a report reason other than `incorrect_place_data`. The person is told the rule and never the reason.

## The waiting list

All open reports about one record are one **case**, so a record that ten people report is decided once. A database trigger puts each new report into its case, so no way of reporting can forget it.

- Urgent items come first, then the longest waiting. Harassment and unsafe activity make a case urgent, and one urgent report is enough. The owner may choose other reasons.
- `dueAt` is 24 hours after the first report (C22). The dashboard marks what is close to it.
- The list shows 50 items and counts the rest in `waiting`.
- [Photos and covers](PHOTOS.md#the-check-by-staff) are in the same list as `photo`, new [communities](COMMUNITIES.md#the-check-by-staff), first [events](EVENTS.md#the-check-of-a-first-event) and every [listing](OPPORTUNITIES.md#the-check-by-staff) as `content_check`, and communities that lost their owner as `ownerless_community`. [Places](PLACES.md#the-work-of-the-team) are there as `place`, and are decided on their own page. The view `wecan.staff_queue` puts all of them together.

## Reviewing a case

A case shows each report with its reason, note and reporter, and a copy of the text as it was when it was reported. Editing or deleting the text afterwards hides nothing. Staff see only what was reported: no route opens a chat.

| Decision | What changes | The person | The reporters |
| --- | --- | --- | --- |
| Dismiss | The case is closed | Not told | `report_reviewed` |
| Remove the content | The text is gone and the case is closed | `content_removed`, with the rule | `report_reviewed` |
| Warn, suspend or ban, with `caseId` | The case is closed by the action | Told as described below | `report_reviewed` |

What removing means: a profile loses its bio and is hidden until the person writes a new one and shows it again. A connection request loses its introduction. A message shows as deleted, and open chats learn it at once. A [photo](PHOTOS.md#reports) is taken away. An activity or event is cancelled, a community or listing closed, and nobody sees it any more. A post or reply of a community loses its text, and an application its introduction.

To remove the content and act on the account as well, remove first and then send the action with the same `caseId`.

- **Reports that arrive during a decision.** Dismissing sends back the number of reports that were seen. When there are more, the answer is 409 `case_changed` and nothing is closed. A report that arrives a moment later opens a new case, so none is lost (tested with both sent at once).
- **Reporters** learn that their report was reviewed, never the outcome. The reported person never learns who reported them.

## Actions on accounts

| | Warning | Suspension | Ban |
| --- | --- | --- | --- |
| Who | Staff | Staff, for 1 to 90 days | A manager with a code from the last 10 minutes |
| Signing in and open sessions | Unchanged | Refused, and every device is signed out at once | The same |
| Seen by others | Unchanged | Hidden at once | Hidden at once |
| Told by | Notification and email | Email with the end | Email |
| Ends | — | By itself within an hour after its time, or lifted by staff | Only when a manager takes it back |

- Nothing is deleted. After a restriction ends the person can sign in again and gets an email. The profile stays hidden until they show it again.
- A ban can replace a suspension. To change the length of a suspension, staff lift it and set a new one, so the record shows both.
- An account that is deactivated or waits for its deletion keeps that state. When the person comes back, the database makes it suspended or banned instead of active, so leaving and coming back avoids nothing (tested).
- Every email about a rule names WeCan support for a second look. Appeals inside the app belong to a later part of the [roadmap](../../ROADMAP.md).
- An account without a confirmed email address, for example one made with a phone number, gets no email. The sign-in page still refuses it.

## Who may decide about whom

Nobody decides about themselves. Staff also leave to a manager everybody on the team and the connections of their own account (section 14). Such items are missing from their list and only counted in `forOthers`, and opening one answers 404 for a case and 403 `conflict_of_interest` for an account. The database checks this again inside each decision, so a role that changed a moment ago has no effect.

A case about the only manager waits until there is a second one.

## Finding an account

The search takes a whole username, email address or phone number with its country code. Part of one finds nothing, so nobody can browse the people of the app. An address or number is found only when it is confirmed. The answer names the account and never repeats a contact.

## Banned words

An added word works on every server within a minute, for texts saved from then on. Texts that are already public stay, and are handled by reports. One entry covers capitals, accents, spacing and Nepali spelling variants, see [SAFETY.md](SAFETY.md#banned-words). A removed word is switched off, not erased, and the record keeps who did it and why.

## Errors

| Status and `code` | When |
| --- | --- |
| 400 `invalid_input` with `field` | A field is missing or not usable |
| 401 `unauthenticated` | No live staff session, also for every token of the app |
| 403 `forbidden` | The route or the ban needs a manager |
| 403 `confirmation_required` | Banning, or taking a ban back, needs a new code |
| 403 `conflict_of_interest` | Somebody else on the team has to handle this account |
| 404 `not_found` | Unknown, already decided, or only for somebody else |
| 409 `case_changed` | More reports arrived since the case was opened |
| 409 `already_restricted`, `not_restricted` | The account is suspended or banned already, or is neither |
| 409 `already_listed` | The word is on the list |

## Data

Migration `028_moderation.sql` groups the existing reports into cases and adds the tables below. An older API version keeps working beside it, because the trigger fills in the new column.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Case: record, person, times, outcome | Deciding once | Staff | For good, without any text |
| Note and copied text of a report | Judging what happened | Staff | 12 months after the case is closed (C33), removed by an hourly job |
| Restriction: kind, rule, times | Keeping it in force | Staff | For good, also after the account is deleted |
| Notice: kind, rule, time | Telling the person | That person | The account is deleted |
| Decisions in `wecan.staff_actions` | Showing who decided what and why | Managers, and staff for an account they open | For good, see [the record](STAFF_ACCOUNTS.md#record-of-actions) |

Logs never contain a name, a contact, a search, a reported text, a note or a reason.

## Database role

The new role `wecan_moderation` in [tools/sql/moderation-role.sql](../../../tools/sql/moderation-role.sql), connected through ConnectionStrings__WeCanModeration, which the API requires while the token server is on. It reads the reported copies and the public profile, changes the state of an account and signs it out. It cannot read a chat, a password hash or a birth date, change a contact or a name, delete anything, or change the record. Removing content goes through one database function. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migration 028, creates the role and adds ConnectionStrings__WeCanModeration to `.env` without changing other values. Run the Postman folder "16. Staff accounts" up to "Sign in" first, and set `otherUserId` to a second account as for folder 12. The folder "17. Report review" then reports that account and decides about it.

## Later

- The dashboard website, statistics, appeals and support recovery follow the [roadmap](../../ROADMAP.md#admin-dashboard-and-5e-deferred-built-last).
- To be decided by the owner: which reasons are urgent, the longest suspension by staff, and how a banned person is recognized who deletes the account and signs up again.
