# Module 2 launch readiness

**State on 2026-12-25: Module 2 is merged into `main`.** The owner approved it after an independent review and a full check on a Mac. All seven features are switched off, and nothing is deployed. This page covers pull requests 36 to 70. The findings and what became of them are in [MODULE_2_REVIEW.md](MODULE_2_REVIEW.md).

## 1. Recommendation

Merging and launching are two decisions. The merge put the code on `main`. It switched nothing on and shows nothing to anybody.

| Question | Answer |
| --- | --- |
| Merged? | **Yes**, on 2026-12-25 with the owner's approval. No P0 or P1 finding was open. [How it went](#10-merge) |
| Ready for the public? | **No.** The app, the dashboard, the outside accounts, the legal texts, the staff and an independent security review are missing. [Section 9](#9-before-the-public-launch) lists what is left |
| Anything that must stop at once? | No. Nothing is deployed |

## 2. Test results

Measured on 2026-12-25 on one machine with four processor cores.

| Check | Result | Notes |
| --- | --- | --- |
| Conventions (`tools/verify.py`), secrets, locked restore with the vulnerability audit, format, Release build without warnings | Passed | |
| Architecture, domain and application tests | 7, 683 and 461, all passed | |
| Integration tests, with authorization, migrations, database rights, contract, concurrency and lifecycle | **1,216 of 1,216 passed** | All of Module 1 and Module 2 together, with the corrections of pull request 70. All tests together: 2,367 |
| The full check with Bash 3.2, the version of macOS | Passed, every group found its tests: 262, 346, 239 and 369 of the API | Run on Linux with Bash 3.2.48 |
| The full check on a Mac | Passed: 2,367 tests, none failed or skipped, no warnings | Run independently on the owner's Mac, on pull request 70 |
| Independent review of pull request 69 | All 2,321 tests of that revision passed, two findings | [Both are corrected](MODULE_2_REVIEW.md#found-by-the-independent-review) |
| "Backend standards" on GitHub | Passed on the last commit of 36 to 70, on 36 again before its merge, and on `main` after it | The check now runs the API tests in four parts side by side, because it had reached its limit of 20 minutes. It takes about 9 |
| All seven features together | Passed | `VisibilityTests` and `DeletionTraceTests`, with every switch on |
| Contract of Module 1 | Compatible | All 32 operations of `main` are there. `GET /account/names` has two new fields, `displayNameRequired` and `usernameRequired`. Nothing was removed, renamed or made stricter in form. New names have to pass the word filter |
| Module 1 on the new database | Passed | All 476 integration tests of `main`, with the code of `main`, against migrations 001 to 051 |
| Upgrade from Module 1, a failed migration, and recovery | Passed | 50,000 accounts, no account changed. [The rehearsal](#rollout-recovery-and-rollback) |
| Database rights | Passed | `registration_checks.sql` lists what each of the 29 roles may do. Compared with Module 1, roles only gained rights that a feature needs |
| Speed, 20,000 people, four servers, 40 readers | Passed: 95 of 100 within 140 ms, half within 24 ms, slowest 602 ms | The target is 500 ms for 95 of 100. The slowest address, `/people`, needs 231 ms |
| A slow connection | Passed | 1,000 phones, 50 of them stuck: the others heard 30 signals in order in under 5 seconds |
| The account page in a browser | Passed | Chromium, phone size: wrong password, a suspension with its rule and end, an appeal, and a deletion |

### Not tested, and why

| Kind | What |
| --- | --- |
| Tested with stand-ins only | Google and Apple sign-in, Apple's notices, email, WhatsApp codes, Firebase phone alerts, photo storage, the map download |
| Needs outside accounts | Firebase, Cloudflare R2, Amazon SES, WhatsApp, Apple and Google credentials |
| Needs real phones | Phone alerts and quiet hours, a lost connection during a chat, sign-in and return to the app, photo upload over mobile data |
| Needs hosting like production | Speed, several servers behind one address, WebSockets, about 185 database connections for each server, backup and restore |
| Not tested at all | Migrating a real copy of production, use over many days, the dashboard and the app, which do not exist |
| Not done | An independent security review and a penetration test |

The speed figures come from a local machine. They say nothing certain about production.

## 3. Who sees what

What other app users see of a person in each state. It comes from reading the code and from `VisibilityTests`, which open every reading address of the contract.

| State | Lists, search, first screen, details | Saved items | Their plans, listings, sessions | Private chat | Live updates and alerts |
| --- | --- | --- | --- | --- | --- |
| Active, hidden from People | Not in People or WE CAN NOW | Entry without a title | Their public plans stay | Goes on | Yes |
| Blocked, either way | Nothing | Entry without a title | Nothing | Closed for writing, history stays with the name of that time | None between the two |
| Suspended or banned | Nothing | Entry without a title | Nothing | No new messages reach the person | Sessions ended, none sent |
| Warned | As before. Nobody else learns of it | As before | As before | As before | Yes |
| Left or removed from a plan or community | Only what everybody may see | Entry without a title | Nothing meant for members | The group chat is gone for the person | None of the group |
| Deactivated or waiting for deletion | Nothing | Entry without a title | Hidden or cancelled (C25) | Name and photo hidden | None |
| Deleted | Nothing | Entry without a title | Removed | The other person keeps the chat, without a name | None |
| No birth date, or under 18 | Nothing | Entry without a title | Nothing | Discovery refuses the person | None |
| Not a member of a private community or plan | Only what the owner made public | — | No posts, members or hidden meeting place | — | None |

| Role | May | May not |
| --- | --- | --- |
| Staff | Read cases, warn, remove content, suspend up to 90 days, check photos and listings | Ban, lift a ban, decide about themselves, their own connections or other staff. See the evidence of child abuse |
| Manager | The same, and ban, lift a ban, answer matches with a banned person, see restricted evidence, switch features, invite and remove staff | Decide about themselves |
| App user | Nothing of this. The routes for staff ask for another sign-in | — |

## 4. Outside services and secrets

| Service | For | State |
| --- | --- | --- |
| Hosting with PostgreSQL 16 or later and WebSockets | Everything | Not chosen |
| Cloudflare R2, private bucket | Photos | Built, account missing |
| Firebase | Phone alerts | Built, project missing |
| Amazon SES | Codes, notices, staff alerts | Decided for production, not built yet (R22). Resend is built and stays for development |
| WhatsApp | Codes for phone numbers | See the Module 1 documents, account missing |
| Google and Apple developer accounts | Sign-in, stores | Owner |
| Download of the map data | Places | Built, never run with the real file |
| Monitoring and alarms | Noticing a failure | Missing. There is no health address and no metrics |

Secrets stay in the secret store of the hosting. The fingerprints of [section 6 of the review](MODULE_2_REVIEW.md#6-proposal-returning-after-a-ban) need a key of their own, which exists only when the owner switches them on.

## 5. The admin dashboard

It does not exist, and C21 wants it before launch. The backend offers 47 operations for staff. Minimum for the launch:

1. Sign-in with the six-digit code, invitations, and removing staff.
2. The queue with levels, and one page for each kind of case: report, photo, community, event, listing, place, change after approval, name, appeal, return after a ban.
3. An account view with its history, warning, suspension and, for managers, ban.
4. Feature switches with a reason and a second confirmation.
5. The record of staff actions, and how long cases wait.
6. For sensitive evidence: a warning first, no download, and each opening recorded.

## 6. The Flutter app

- All screens of the seven features, and the sign-in of Module 1.
- Text for every error `code`, in English and Nepali.
- Reports with the new reasons and the emergency numbers, block and report on every profile and content.
- "Waiting for a check" next to the approved version, and the reason of a refusal.
- Quiet hours, the choices for alerts, and asking for the alert permission only when it makes sense.
- Deleting the account inside the app, and the link to the web page.
- A forced new name, a suspended account with its rule and end date, an appeal.
- The credit of OpenStreetMap and of the area data.
- Reconnecting: after a break the app reads the lists again, because live updates only say that something changed.

## 7. Legal, privacy and stores

| Needed | Source |
| --- | --- |
| Deleting an account starts in the app. People are told what is kept | [Apple 5.1.1(v)](https://developer.apple.com/help/app-review/guideline-reference/5-1-1-account-deletion/) |
| The same on a public web page, named in Play Console | [Google Play](https://support.google.com/googleplay/android-developer/answer/13327111?hl=en) |
| Filter, report, block, timely answers and a published contact | [Apple 1.2](https://developer.apple.com/app-store/review/guidelines/), [Google Play](https://support.google.com/googleplay/android-developer/answer/9876937?hl=en) |
| Published standards against child abuse that name the app, a report inside the app, a named contact, and reports to the authority | [Google Play](https://support.google.com/googleplay/android-developer/answer/14747720?hl=en) |
| Terms, privacy policy, the `discovery` document, community rules | Owner and lawyer |
| Two managers and a plan of who reads urgent alerts at each hour of the week ([why](REPORT_REVIEW.md#who-has-to-be-there)) | Owner |
| A lawyer's answer on ban fingerprints, evidence, child abuse material, retention in Nepal, and the OpenStreetMap licence | Owner |

## 8. Before the merge, all done

- [x] The owner approved the plan (2026-12-25)
- [x] Steps B1 to B9
- [x] Every requirement page says the new decisions
- [x] The full check passes here on the last commit with code
- [x] Final review of the whole branch
- [x] The two findings of the independent review are corrected
- [x] "Backend standards" is green on the last commit on GitHub
- [x] The full check passes on the owner's Mac
- [x] The owner's explicit approval to merge (2026-12-25)

## 9. Before the public launch

- [ ] Amazon SES, decided for production email, is built and tried with the real account (R22)
- [ ] Independent security review, and its findings closed
- [ ] Dashboard and app finished, and tested on real iPhones and Android phones
- [ ] Every service of section 4 connected and tried
- [ ] Speed test and restore from a backup on the real hosting
- [ ] Staff named and trained, somebody on call day and night, the child safety contact named
- [ ] Support address, legal texts and both web pages published
- [ ] Lists of interests, languages, categories, skills and banned words read by a person who speaks both languages
- [ ] The first import of Places looked at
- [ ] The emergency numbers called and checked
- [ ] The privacy policy names the choices of [swiping](SWIPING.md#data), and store texts and screenshots show no dating words

The other steps for operators are in [LAUNCH_CHECKS.md](LAUNCH_CHECKS.md#before-launch).

## Rollout, recovery and rollback

Rehearsed on 2026-12-25 on a private copy of a Module 1 database with 50,000 made-up accounts. It has to be repeated on a copy of the real database, on the real hosting, before it is used there.

**Before.** Back up the database, restore the backup into a new database, and compare the number of accounts. Keep all seven switches off.

**Rollout.**

1. Apply the migrations after the last one that ran, in order. For a Module 1 database these are 020 to 059. Each runs in one transaction. Set `lock_timeout` in the session, because not every migration sets it.
2. Run `tools/apply-roles.sh` as the owner of the database. It creates the 16 new roles and adds the new grants to the roles of Module 1. A script in `tools/sql` alone stops at a role that exists. Then set the passwords and the connection strings.
3. List the accounts that were suspended before staff could keep a record (R23):

   ```sql
   SELECT u.id FROM wecan.users u
   WHERE u.status = 2 AND NOT EXISTS (
       SELECT FROM wecan.account_restrictions r WHERE r.user_id = u.id AND r.ended_at IS NULL);
   ```

   Staff cannot lift these, and they never end by themselves. A member of staff looks at each one and suspends it again with a reason. It then has an end, a notice and a record, and can be lifted or appealed. This is a decision about a person, so no script makes it. There are no such accounts today.
4. Start the new version next to the old one, and then stop the old one. The old one works on the new database, see the test results.
5. Try sign-in, then let a manager [switch features on](FEATURE_SWITCHES.md), one at a time.

**What the rehearsal showed.**

| Step | Result |
| --- | --- |
| Backup and restore | 0.6 and 1.0 seconds, all accounts identical |
| Migrations 020 to 051 | 1.5 seconds together, the slowest 75 ms, no account changed |
| Roles | 16 created, 12 extended. A second run changed no grant |
| A migration made to fail half way (026) | It undid itself completely. After the cause was removed, it and all later ones ran through |
| Restored copy, then upgraded | The same tables, functions and constraints as the original |

**When something goes wrong.**

| Problem | Step |
| --- | --- |
| One feature | Switch it off. Every server follows within 15 seconds, and nothing is lost |
| The new version | Go back to the version before. The new tables stay and do no harm |
| A migration fails | It undid itself. Remove the cause, or correct it with a **new** migration, and start again |
| Data is damaged | Switches off, restore the backup into a new database, compare, and only then change over. What people did after the backup is lost, so the hosting should also offer recovery to a moment in time |

There are no migrations that go backwards. Removing the new tables would delete what people wrote, so it is never the first step.

## 10. Merge

Every pull request builds on the one before, and each branch holds the whole branch before it (checked with Git). Merging only a part would have left known P1 findings on `main`, so the whole stack went in together.

| Pull requests | Content |
| --- | --- |
| 36, 37, 38 | Profile and areas, block and report, shared parts |
| 39, 40 | Connections, chat |
| 41, 42, 43 | Staff, moderation, photos |
| 44, 45, 46 | People, WE CAN NOW, Activities |
| 47, 48, 49, 50 | Communities, posts, Events, covers |
| 51, 52, 53, 54 | Places, places in plans, Opportunities, applications |
| 55, 56, 57, 58 | Phone alerts, first screen, search, launch checks |
| 59 | The first review |
| 60 to 68 | Corrections B1 to B9 |
| 69 | The final review |
| 70 | Corrections after the independent review, and this report |

**Merged on 2026-12-25 from the top down:** 70 into the branch of 69, 69 into the branch of 68 and so on, each with a merge commit. Pull request 36 went into `main` last and held everything.

- After each merge, the contents were compared with the reviewed revision `0ecf2ed` of pull request 70. They were identical every time, and so is `main`.
- `main` changed once, from Module 1 to the complete Module 2. It never held a half-built state.
- "Backend standards" and "Owner approval" passed on 36 before its merge. No check or rule was bypassed.
- The merge commit in `main` is `fe124b1`. "Backend standards" passed on it as well.
