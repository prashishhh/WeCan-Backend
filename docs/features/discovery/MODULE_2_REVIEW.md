# Module 2 review

**Final review, 2026-12-25.** The first review covered pull requests 36 to 58 and found 31 points. The owner approved all nine correction steps on the same day. They are pull requests 60 to 68. An independent review of pull request 69 then found two more, R32 and R33, which pull request 70 corrects. This page now says what became of each finding. Sections 5 to 9 stay as they were approved; where a guide of a feature differs, the guide is right. [MODULE_2_LAUNCH_READINESS.md](MODULE_2_LAUNCH_READINESS.md) holds the test results, what is untested, the launch list and the merge order.

This is the builder's own review. It does not replace the independent security review that the [coding standard](../../CODING_STANDARD.md) requires.

## 1. Summary

- **An independent review checked the finished work** and ran all 2,321 tests on another machine. It found [two problems that this review had missed](#found-by-the-independent-review). Both are corrected, which the reviewer confirmed. The owner then approved the merge, and Module 2 is on `main` since 2026-12-25.
- **Every P1 finding is closed**, and every P2 finding except R22: Amazon SES is decided for production email and still has to be built. Three of the nine P3 findings are closed. The other six can wait and are listed below.
- **All seven features are built in the backend**, with their shared parts. None is ready for the public, because the app, the admin dashboard, the outside accounts and the legal texts do not exist yet.
- **No route is without its permission check**, and no screen shows somebody it must not show. Tests hold both for every address of the contract, also for the ones that come later.
- **Module 1 still works.** Its 32 operations are all there. One answer has two new fields, and nothing was removed or renamed. [Results](MODULE_2_LAUNCH_READINESS.md#2-test-results).
- **The client's policy document of 2026-12-25 differs from this plan** in several points, which the owner left for later. [Section 11](#11-the-clients-policy-document) lists them.

| Class | Meaning | Found | Closed | Open |
| --- | --- | --- | --- | --- |
| P0 | Critical, resolve at once | 0 | 0 | 0 |
| P1 | Before merging | 8 | 8 | 0 |
| P2 | Before the public launch | 16 | 15 | 1 (R22) |
| P3 | Can wait | 9 | 3 | 6 |

### What became of each finding

| # | State | Pull request | Shown by |
| --- | --- | --- | --- |
| R1 Limits | Closed | 60 | `ActivityRulesTests`, and the test class of each limited operation |
| R2 Changes after approval | Closed. The rule for venues was still too loose, see R32 | 63, 70 | `UpdateCommunityTests`, `UpdateEventTests`, `UpdateOpportunityTests`, `VenueCorrectionTests` |
| R3 Urgent reasons | Closed | 61 | `ReportRulesTests`, `ReportContentTests` |
| R4 Reported photos deleted | Closed | 61 | `GetReportCaseTests.AReportedPersonCannotTakeTheEvidenceAwayByLeavingAsync` |
| R5 Second report lost | Closed | 61 | `ReportContentTests.ALaterUrgentReasonJoinsTheOpenCaseAndRaisesItAsync` |
| R6 Names | Closed | 62 | `PublicNamesTests`, `RequireNewNameTests` |
| R7 Return after a ban | Closed, **off until a lawyer confirms it** | 65 | `ReturnAfterBanTests` |
| R8 Deletion for restricted people | Closed | 64 | `DeleteAccountOnPageTests` |
| R9 Learning why, and appeals | Closed. The support address is still missing | 64 | `SendAppealTests`, `DecideAppealTests`, `AccountPageHandlerTests` |
| R10 Limit on urgent reports | Closed | 61 | `ReportContentTests` |
| R11 Username search | Closed | 67 | `FindPersonByUsernameTests` |
| R12 Quiet hours | Closed | 67 | `QuietHoursTests`, `QuietHoursAlertTests` |
| R13 Switches for managers | Closed | 66 | `SetFeatureSwitchTests`, `ListFeatureSwitchesTests` |
| R14 Nobody told of an urgent report | Closed | 61 | `StaffAlertTests` |
| R15 Reading evidence not recorded | Closed | 61 | `GetReportCaseTests.OnlyAManagerSeesTheEvidenceOfChildAbuseAndEachLookIsRecordedAsync` |
| R16 Copying the list of people | Closed | 60 | `GetPersonTests.NobodyCopiesEverybodyAsync` |
| R17 Live signals wait for a slow phone | Closed | 68 | `LiveDeliveryTests.SlowPhonesHoldUpNobodyAsync` |
| R18 New name after a block | Closed | 62 | `GetConversationTests.ANewNameDoesNotReachSomebodyWhoWasBlockedAsync` |
| R19 Staff without a linked account | Closed. The answer "has no account" cannot be checked | 66 | `InviteStaffTests` |
| R20 No end for old records | Closed for reports, restrictions and ban codes. The record of staff actions has no end yet, a question for the lawyer | 65 | `ReturnAfterBanTests.ClosedReportsGoAfterTwoYearsAndOpenOnesStayAsync` |
| R21 No rollout plan | Closed. Rehearsed on a copy with made-up accounts | 68 | [The rehearsal](MODULE_2_LAUNCH_READINESS.md#rollout-recovery-and-rollback) |
| R22 Amazon SES | **Decided, not built.** The owner chose Amazon SES for production ([requirements](../registration/REGISTRATION_REQUIREMENTS.md#4-verification-and-passwords)). Resend is built for development. SES needs the AWS account, so it comes with the hosting | — | — |
| R23 Suspended before Module 2 | Closed by a step of the rollout | 68 | `LiftAccountRestrictionTests.AnAccountSuspendedBeforeStaffHadARecordIsTakenOverAsync` |
| R24 Case of an earlier owner | Closed | 61 | `ReportContentTests.ACommunityWithANewOwnerGetsACaseOfItsOwnAsync` |
| R25 Indexes, deletion reads all group chats | Closed. The deletion now reads only the chats of the person. No index was added: accounts, staff accounts and cases keep their row for good, and no query searches by these columns | 68 | `ActivityChatTests.ItGoesWithTheLastMemberWhoseAccountIsDeletedAsync` |
| R26 to R31 | Open, can wait | — | Suggestions in [section 4](#4-findings) |
| R32 Another entrance passed as a spelling correction | Closed | 70 | `ChangedEntranceTests`, `VenueCorrectionTests`, `UpdateEventTests` |
| R33 The full check failed on macOS | Closed. Confirmed on the owner's Mac | 70 | The full check, run by Bash 3.2 on Linux and on a Mac |

### Found by the independent review

**R32, P1: people could be sent to another entrance without a check.** A venue counted as corrected when no more than two letters differed. "North Gate" and "South Gate", or "West Entrance" and "East Entrance", differ by two. The new entrance showed at once, and staff never saw it. The two tests of the independent review failed before the correction and pass now.

Now a change applies at once only when capitals, spaces and punctuation differ. Every other change waits for staff, in every script. The number of letters no longer counts, and there is no list of words for directions, because a list would miss names such as "Boat House" and "Goat House". The price is that a corrected spelling waits for staff too. The tests cover directions, sides, floors, gates and entrances in English, Nepali and Nepali in Latin letters. They also follow a registered guest through an approval and a refusal: the guest sees the old entrance and hears nothing while the change waits, hears of the new one when staff approve it, and never sees a refused one. [The rule](CONTENT_CHANGES.md#what-waits-and-what-applies-at-once).

**R33, P2: the full check failed on macOS.** Bash 3.2, which macOS brings, left a backslash in the filter of the last group of tests. That group found no test, and the check failed as it should. The filter is now written out directly, and both versions of Bash build the same four groups. The rules of the check are unchanged. The scripts that create a database also refuse an installation older than PostgreSQL 16 or without XML support, with a reason, before they change anything. [Prerequisites](../../../README.md#postgresql-16-with-xml-support).

## 2. Features

"Backend" means built and tested here. No feature has an app screen, and none was tried on a real phone.

| Part | Backend | Still open |
| --- | --- | --- |
| Profile, interests, goals, languages, skills, areas | Complete | Lists to be read by a person who speaks both languages |
| Photos and covers | Complete | The real storage is untested |
| Connections, blocking | Complete | — |
| Reports, staff, moderation, appeals | Complete | The dashboard |
| Private and group chat, live updates | Complete | Many real phones at the same time |
| Notifications, phone alerts, quiet hours | Complete, sending tested with a stand-in | Firebase |
| People, search by username | Complete | — |
| WE CAN NOW | Complete | — |
| Activities | Complete | — |
| Communities, posts | Complete | — |
| Events | Complete | — |
| Places | Complete, with sample map data | The real import is untested |
| Opportunities | Complete | — |
| Search, saved items, first screen, My Discovery | Complete | — |
| Feature switches | Complete, all off | The dashboard |

Left out on purpose and documented: repeating plans, recent searches on the server and a "verified" badge.

## 3. Decisions of 2026-12-25 and what they replace

| Subject | Earlier or built | Now | Finding |
| --- | --- | --- | --- |
| Event 1,000 seats | 1,000 | 1,000 | Matches |
| Connection requests a day, 30 days after a decline, final second decline | Built | The same | Match |
| Photo file 10 MB, made smaller before storage | Built: two JPEG sizes, the original is never stored | The same | Match |
| 20 posts and 100 replies a day, 60 days for a listing, 500 saved items | Built | The same | Match |
| Longest suspension 90 days, only managers ban or end a ban | Built | The same | Match |
| Contact details and links in activities refused | Built | The same | Match |
| Profile views | 300 an hour | 100 an hour | R1 |
| Requests to the same person | 3 in 24 hours | 1 in 24 hours, cancelled ones included | R1 |
| Photo uploads | 20 a day | 10 a day | R1 |
| Longest activity | 14 days | 7 days | R1 |
| Events ahead | 90 days | 180 days | R1 |
| Changes after approval | C17 and C18: free, for a listing the text only | A new check, and the approved version stays | R2 |
| Report reasons | Six | Ten, with escalation | R3 |
| Names | Not filtered | Filtered, and staff can require a change | R6 |
| Search for people | None | By the exact username | R11 |
| Quiet hours | None | Chosen by each person | R12 |
| Switches | Database owner only | Managers, through the dashboard | R13 |
| Restricted people | Cannot delete the account | Can, after proving who they are | R8 |
| Return after a ban | Not prevented | Prevented | R7, [section 6](#6-proposal-returning-after-a-ban) |

The requirements page says the new rules since pull requests 60 to 67.

## 4. Findings

File names are shortened to the class or migration. "Shown by a test" means that a temporary test against the real API proved it in this review. Those tests were not committed; the corrections added permanent ones. The findings below are kept as they were written. [Section 1](#what-became-of-each-finding) says what became of them.

### P1 — before merging

| # | Finding and evidence | Impact | Correction | Verification |
| --- | --- | --- | --- | --- |
| R1 | Five limits differ from the new decisions: `PeopleRules.ProfilesPerWindow` 300, `ConnectionRules.PerPersonAndWindow` 3, `PhotoRules.UploadsPerWindow` 20, `ActivityRules.LongestDuration` 14 days with a CHECK in `032_activities.sql:19`, `PlanTime.FarthestStart` 90 days, shared by activities and events | The app would show limits the owner did not choose | Change the constants, split the limit for events from the one for activities, and tighten the CHECK in a new migration | Tests at and above each limit, sent at once and repeated |
| R2 | An approved community, event and cover are treated differently. `PostgresCommunities.UpdateAsync` (line 116) and `PostgresEvents.UpdateAsync` (line 135) publish any new text, category and online link at once. For a listing, `040_opportunities.sql:125` checks the title and description but takes the approved listing off the list, and other fields change freely | Something harmless is approved and then turned into something else | [Section 5](#5-proposal-changes-after-approval) | Swap after approval, two edits at once, edit during a decision, refusal, report on both versions |
| R3 | No reasons for a person under 18, self-harm, child abuse or a credible threat. `022_safety.sql:29` allows 1 to 6, and only harassment and unsafe activity are urgent (`028_moderation.sql:46`) | The most serious reports look like "objectionable content" and wait up to 24 hours | [Section 7](#7-proposal-urgent-reports) | Order of the queue, each reason on each kind of content |
| R4 | **Reported photos are deleted with the account**, also while the case is open. `PostgresAccountDeletions` line 271. Shown by a test. [PHOTOS.md](PHOTOS.md) says so, but C27 says that staff keep a copy of anything reported | A person destroys the evidence by leaving | Keep a photo that a report still shows, for staff only and only as long as the copied text | Delete the account with an open and with a closed case |
| R5 | **A second, more serious report is lost.** While a report is open, the same person's next one about the same content returns the first one and ignores the new reason (`PostgresReports.OpenReportAsync`). Shown by a test: "scam" and then "unsafe activity" stays not urgent | Somebody who learns more cannot raise the alarm | Add the new reason and note to the open case and raise its urgency | Report twice, in both orders |
| R6 | **Names are not filtered**, at sign-up or later. Eight whole usernames are reserved (`Username.cs:26`). Shown by a test: a word from the banned list as display name, and `wecan_support_team` as username | Insults on every card, and accounts that look like the WeCan team. Module 1 requires both to be prevented (requirements, section 3) | [Section 8](#8-smaller-proposals) | English and Nepali names that must pass, names that must not |
| R10 | Urgent reports count toward 10 reports a day (`PostgresReports.LimitEndsAsync`) | Somebody attacked by a group cannot report the eleventh account, whatever it does | A separate, higher limit for the urgent reasons | The 11th report, urgent and not |

### P2 — before the public launch

| # | Finding and evidence | Impact | Correction | Verification |
| --- | --- | --- | --- | --- |
| R7 | **A ban ends with a new account.** Restrictions are kept (`028_moderation.sql:81`), but sign-up never looks at them, and the deletion removes every contact they could be compared with. Shown by a test: banned while waiting for deletion, deleted, and signed up again with the same email address | Bans mean little. The [roadmap](../../ROADMAP.md) names this as missing | [Section 6](#6-proposal-returning-after-a-ban), after the owner's approval | Same Google or Apple account, same email, recycled number |
| R8 | Suspended and banned people cannot delete their account: they cannot sign in, and `PostgresAccountDeletions` line 48 accepts active accounts only. Shown by a test. There is no web page to ask for deletion | Apple and Google Play require it, without an exception for restricted accounts | [Section 8](#8-smaller-proposals) | Restricted account, wrong code, cancelling, no normal access afterwards |
| R9 | A phone account learns nothing about a warning by email, a suspension or a ban. The sign-in page says only "This account can't sign in right now" (`SignInController.cs:264`). Appeals are not built, and no support address exists | The person cannot understand or challenge the decision | Show the rule, the end date and the way to appeal after the password or Google or Apple was accepted. Record appeals for staff, decided by somebody else where possible | Phone, email, Google and Apple accounts |
| R11 | No search by exact username | Owner's decision | [Section 8](#8-smaller-proposals) | Hidden, blocked both ways, suspended, guessing |
| R12 | No quiet hours in `042_phone_alerts.sql` | Owner's decision | [Section 8](#8-smaller-proposals) | Over midnight, another time zone, the end of the night |
| R13 | Only the database owner can use the switches, and nobody records who did and why (`024_discovery_shared.sql:7`, `discovery-role.sql:12`) | Owner's decision. In an emergency a manager depends on an operator | Operations for managers with a recent code, a reason, a confirmation and the record of staff actions | Staff and app users refused, 15 seconds on every server |
| R14 | Nobody is told when an urgent report arrives. The queue is only seen by somebody who has it open | One staff member (C36) cannot watch it day and night | An email to staff and managers at once, and again when nobody opens the case | Delivery, repetition, no details in the email |
| R15 | Reading a report, its photos and a person's account is not recorded. Only decisions are (`GetReportCaseHandler`) | Misuse of sensitive evidence cannot be found | Record who opened which case and account. Child abuse cases for managers and named staff only | Each read leaves one record |
| R16 | The limit on profile views covers single profiles only (`GetPersonHandler`). The list gives name, username, photo, age and area of up to 1,000 people for each filter, at 120 requests a minute | Copying everybody stays possible through the list | A limit on list pages an hour, and username searches count as profile views | A script that pages through all filters |
| R17 | Live signals are passed on one after the other, and one phone with a bad connection can hold each up for 5 seconds (`PostgresLiveSignals` line 31, `LiveDeliveryService` line 21). Every signal also reads the session of each phone | Chat becomes slow for everybody on that server when many are online | Deliver without waiting for each other, in order for each phone | Load test with slow connections |
| R18 | The other person's **new** name stays visible in an old private chat after a block (`PostgresConversations` line 38). Shown by a test. The photo is hidden | A blocked person can follow somebody's new name | Show the name from before the block, or "WeCan user" | Block, rename, read the chat |
| R19 | A member of staff is kept from cases about themselves and their connections only if their own app account was linked (`028_moderation.sql:71`), and linking is optional | The protection can be missing without anybody noticing | Ask for it in the invitation: an account or a confirmed "none" | Invitation without an answer is refused |
| R20 | Restrictions and case records are kept "for good" ([REPORT_REVIEW.md](REPORT_REVIEW.md)), while Module 1 asks to limit them | Unlimited retention needs a reason in privacy law | Fixed periods, see [section 6](#6-proposal-returning-after-a-ban) | Cleanup test |
| R21 | No rollout, recovery and rollback plan for migrations 020 to 043 | An operator would improvise | A first version is in [the readiness page](MODULE_2_LAUNCH_READINESS.md#rollout-recovery-and-rollback). A drill on a copy is still needed | The drill |
| R22 | Amazon SES is decided for production email and not built. Only Resend exists | No sign-up codes, staff alerts or appeal answers in production without it | Build it with the hosting | Real delivery |

### P3 — can wait

| # | Finding and evidence | Suggestion |
| --- | --- | --- |
| R23 | An account that was suspended before Module 2 has no record in `account_restrictions`, so staff cannot lift it. Shown on a test database. No production data exists | A step in the rollout that adds the records |
| R24 | After a community changed hands, new reports join an open case about the earlier owner (`028_moderation.sql:47`) | Open a new case when the person differs |
| R25 | `conversations.high_id`, `communities.former_owner_id` and some references to staff have no index, and completing a deletion reads all group chats | Add the indexes with the next migration that touches them |
| R26 | One person can hold a seat in every event and activity at the same time | Watch it after launch. A limit on coming plans if it is misused |
| R27 | The ownership of a community passes without the new owner's agreement | Ask first, if owners complain |
| R28 | A person who left a private chat and stays connected cannot open it again without a new request | A "write again" action |
| R29 | Removing a reported profile hides it and clears the bio, and the person can show it again at once with a new one | Enough with a warning. Consider a check after repeated removals |
| R30 | A suspension can be lifted and given again, so one person could keep somebody out for longer than 90 days | Every step is recorded. Show the total in the account view |
| R31 | "insta: name" and "@name" pass the check for contact details | Add the usual app names to the check |

## 5. Proposal: changes after approval

One shared rule for communities, events and opportunities:

1. A material change to something approved is saved as a **proposed version**. The approved one stays public, unchanged.
2. Staff see both versions side by side, with what differs. They approve, or refuse with a reason.
3. Approving replaces the public version in one step. Refusing discards nothing: the owner sees the reason and can edit the proposal or drop it.
4. Another edit replaces the waiting proposal and gives it a new number. A decision names the number that staff read, so a text that changed in between is never approved (404, the check is gone; [changes of approved content](CONTENT_CHANGES.md)).
5. Every decision stays in the history. Reports, removal and closing work on the public version as before.

| Kind | Material, waits for staff | At once, with validation and notifications |
| --- | --- | --- |
| Community | Name, description, rules, category, area, a change from private to public | Joining rule, a change to a stricter visibility |
| Event | Title, description, category, online link | Date, time, capacity, registration deadline, link to a community |
| Opportunity | Title, description, category, skills, arrangement, area | Deadline |
| Cover | Already works this way | — |

**The venue of an event, as first proposed.** People have to know the right place in time, and a check can take 24 hours. So the change applies at once after the filters, everybody registered is told, and staff see it in their queue afterwards. A place from the list of Places needs no look by staff.

**Activities and profiles.** Neither is checked before publishing today, so there is no approved version to protect. They keep the word filter, the ban on contact details, reports and staff removal. Photos are always checked.

**Decided by the owner on 2026-12-25:** changes of a trusted organizer are checked too, and a venue at another place or an address that is not confirmed waits for staff. [CONTENT_CHANGES.md](CONTENT_CHANGES.md) says what was built.

**Compatibility.** A new table and new optional fields in the answers. `GET` gives owners `proposal`. `PUT` for communities and events would answer 200 with the state instead of 204, as listings do already. No app uses these routes yet.

## 6. Proposal: returning after a ban

Approved by the owner on 2026-12-25 with two changes: only a permanent ban counts, and the two years start with the completed deletion. [RETURN_AFTER_BAN.md](RETURN_AFTER_BAN.md) says what was built.

**What is kept.** When staff ban or suspend somebody, the backend stores a keyed fingerprint (HMAC, with a key of its own outside the database) of each identifier that was **verified** on the account: the Google or Apple identifier, the email address and the phone number. It also follows a change of these while the restriction lasts. No name, photo, birth date, device, IP address or installation id is kept or compared. The fingerprint cannot be read back without the key.

**What happens at sign-up.** The comparison comes after the new person proved that the identifier is theirs, so nobody can test other people's addresses.

| Match | Effect |
| --- | --- |
| Google or Apple identifier | Sign-up stops with a neutral message and a way to ask for a review by a person |
| Email address | The same, because an address is rarely passed on |
| Phone number alone | **Never blocks.** Sign-up goes on, and staff get a note to look at it. Numbers in Nepal are given to new people |
| Shared device or network | Not used |

- A manager decides reviews. The answer is "let in", which removes the match for this person, or "stays banned". The person is not told about the earlier account, only that a review is needed.
- Staff see the earlier rule, date and kind of match, and no data of the deleted account.
- A suspension works the same way until it ends.

**How long.** Suspension: until it ends. Ban: **suggested 2 years** from the day the account is gone, then the fingerprint is deleted. Longer for child abuse only if a lawyer confirms it. The end of a ban, or a successful appeal, deletes it at once.

**What it cannot do.** Somebody with a new email address and a new number gets in. Preventing that needs identity documents or device tracking, and neither is proposed.

**Legal point.** Google Play allows keeping data for security and fraud prevention if people are told. Apple's text is stricter: it names data the developer is legally required to keep. The privacy policy has to state this storage, and a lawyer should confirm it before launch.

## 7. Proposal: urgent reports

Approved by the owner on 2026-12-25 with one target of an hour for every urgent report. [REPORT_REVIEW.md](REPORT_REVIEW.md#urgent-reports) says what was built.

| Reason | Level | Suggested first look | Who |
| --- | --- | --- | --- |
| Child exploitation or abuse | Critical | 1 hour, day and night | Manager or the named child safety contact |
| Credible threat or immediate danger | Critical | 1 hour, day and night | Any staff, and a manager is told |
| Self-harm or suicide | Critical | 1 hour, day and night | Any staff, and a manager is told |
| Person under 18 | High | 4 hours, day | Any staff |
| Harassment, unsafe activity | High | 4 hours, day | Any staff |
| The others | Normal | 24 hours (C22) | Any staff |

- The queue sorts by level and then by age. A critical case that nobody opened in 30 minutes is sent again.
- **The app helps first.** For the critical reasons it shows, before the form is sent, that WeCan is not an emergency service, with the numbers for Nepal: police 100, the [child helpline 1098](https://findahelpline.com/organizations/child-helpline-nepal-1098) and the [suicide prevention helpline 1166](https://nepal.un.org/en/node/241003). They have to be called and checked before launch.
- **Child abuse.** The content is hidden at once when staff open the case, the material is not copied or downloaded, the evidence is kept for the authorities, and the case is reported to the police or another responsible authority. Which one, and what must be kept, is a question for a lawyer.
- **Person under 18.** Staff can suspend while they check. A person who is an adult gets a way to show it. WeCan stores no identity document for this in the first release.
- The staff guide has one page for each level. It says that staff do not investigate or answer a person in danger alone.

One person (C36) cannot keep a promise of one hour, day and night. A second person on call is needed, or a longer honest target.

## 8. Smaller proposals

Built with small differences, for example the username is a query value, because paths are logged.

**Names (R6).** The banned word list applies to usernames and display names at sign-up and at each change. For a username, dots, underscores and digits at the edges are ignored, and only whole words count, so names such as Dikshit or Assamese ones are not refused by a part of a word. Names with "wecan", "support", "admin", "official" or "moderator" as a word are refused, or go to staff when a real name contains one. Staff can require a new name with a reason: others see "WeCan user" until the person chose one, which works during the 14 and 30 days of waiting. The old username is not free for anybody. It is recorded. The app needs a screen for it.

**Username search (R11).** `GET /people/by-username/{username}`, exact and without capitals. It finds only somebody who chose to appear and may be seen by the caller, with the same card as in People. Everything else gives one 404. It counts as a profile view. **Goals are not compared**, because somebody who types a whole username knows whom they look for.

**Quiet hours (R12).** Off until the person turns them on, with 22:00 to 07:00 suggested. The phone's time zone is stored by name. Notices stay in the app. At the end nothing is sent later except one alert, "You have new notifications", when something is still unread. Exempt: a change or cancellation of a plan that starts within 12 hours, its reminder, and an accepted WE CAN NOW invitation. The lock screen says as little as today.

**Restricted people (R8, R9).** One web page on the sign-in domain, linked in the app and in Google Play. The person signs in as always, or proves the email address or phone number with a code. An active account can ask for deletion there. A restricted one sees the rule, the end and the appeal, and can ask for deletion too. Neither gives an app session. The usual 30 days and the way to cancel stay, and cancelling leads back to the restriction. Both stores accept a check of identity, but not a duty to write to support.

## 9. Correction plan

Each step is one pull request on top of 58, with documents and tests. New migrations start at 044. Migrations 020 to 043 are not edited.

| Step | Content | Findings |
| --- | --- | --- |
| B1 | Limits | R1, R16 |
| B2 | Evidence, new reasons, levels and staff alerts | R3, R4, R5, R10, R14, R15, R24 |
| B3 | Names: filter, protected names, required change | R6, R18 |
| B4 | Changes after approval, for all three kinds | R2 |
| B5 | Restricted people: explanation, appeals, deletion, web page | R8, R9 |
| B6 | Returning after a ban, if approved | R7, R20 |
| B7 | Switches for managers | R13, R19 |
| B8 | Username search and quiet hours | R11, R12 |
| B9 | Live delivery, indexes, missing negative tests, rollout page | R17, R21, R23, R25 |

All nine are built. B1 to B4 held every P1.

Missing negative tests to add on the way: visibility of past members of communities and chats on every screen, a warned account, a member removed while online, and signals to a person blocked a moment ago.

## 10. Decisions needed

All three were answered with yes on 2026-12-25.

| # | Question | Recommendation |
| --- | --- | --- |
| 1 | May the backend keep fingerprints of a banned person's verified identifiers, and for how long? | Yes, as in section 6, for 2 years |
| 2 | Are changes to an event checked when its organizer is already trusted (C17)? | Yes, for every published event. New events of a trusted organizer still appear at once |
| 3 | Start the corrections in the order of section 9, with the suggested values of sections 5, 7 and 8? | Yes |

Needed later, and not in the way of the corrections: a second person on call, the child safety contact, the support address, and a lawyer's answers to sections 6 and 7.

## 11. The client's policy document

"WE CAN Discovery, Policy Questions & Answers" arrived during this review. It calls itself a working draft. **The owner decided on 2026-12-25 to leave its new points out for now and to add them once everything is ready.** They are later work, and change neither the findings nor the plan above. The words "agreed" and "proposed" below are the document's own.

### Where both agree

Staff of WeCan's own check reports. Nobody under 18. Only a manager bans for good. Every sensitive action is recorded, and staff cannot erase it. The main photo shows the person's own face. A refused photo can be replaced, with the reason told, and the approved one stays until then. Photos are checked within 24 hours.

### Later work: where they differ

| Subject | The document | Built or planned | What adding it means |
| --- | --- | --- | --- |
| Fee for a community | One time, NPR 250 or 500 is open. The admin collects it and pays it into the company's account, and staff activate the community (agreed) | Free. Payments are out of scope (C3) | Large. Receipts, refunds and members' shares. **Store risk:** [Apple 3.1.1](https://developer.apple.com/app-store/review/guidelines/) asks for in-app purchase when a payment unlocks something in the app, so the way of paying has to be checked first |
| Number of communities | A member leaves one before joining another (agreed in principle) | Several at once | Medium. Changes joining, invitations and the first screen |
| Venue bookings | Bookings with redemption codes (agreed in principle) | Places are information only | A new feature with contracts and settlement |
| Proof of age | e-NID or citizenship certificate when an age is doubted, checked by staff (agreed) | Suspension while staff check. No documents | Large. Sensitive documents need encryption, their own access rights, short retention and a lawyer |
| Photo check | A free automatic check first, then staff for unclear cases (proposed) | Staff check every photo (C7) | Medium. Costs and accuracy have to be tried. The code allows a change |
| Before the photo is approved | No access to Discovery at all (proposed) | A person may look around, but is not shown and cannot contact anybody | Small |
| Roles | Moderator, senior moderator, manager, and the founder alone as super admin (proposed and agreed) | Staff and manager | Medium, and cheaper before the dashboard is built |
| Who suspends | Senior moderators. Others only in an emergency (proposed) | Every member of staff, up to 90 days | Small, with the roles |
| Appeals | Always another person than the first. The founder for a manager's decision (agreed) | Another person "where possible" (R9) | Small in B5. It needs at least two people, and C36 has one |
| Hours | Normal reports Monday to Friday, critical ones day and night (agreed) | All within 24 hours every day (C22) | Small. Fits the levels in [section 7](#7-proposal-urgent-reports), and needs people on call |
| Community without an admin | The owner names a co-admin, and support may appoint somebody (proposed) | The admin who has served longest takes over (C26) | Small |
| Grooming, exploitation | The manager and the founder at once (proposed) | Manager or the named contact | Small in B2 |

The fee, the venue bookings and the identity documents would each be a project of its own and need a legal answer first. The roles are worth settling before the dashboard is built, because every page of it depends on them.
