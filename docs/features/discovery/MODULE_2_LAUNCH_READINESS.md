# Module 2 launch readiness

**State on 2026-12-25 at commit `169b799`, before any correction.** The findings (R1 to R31) and the correction plan are in [MODULE_2_REVIEW.md](MODULE_2_REVIEW.md).

## 1. Recommendation

| Question | Answer |
| --- | --- |
| Ready to merge? | **Not yet.** Seven P1 findings come first (steps B1 to B4), and the owner asked for a final review after them |
| Ready for the public? | **No.** The app, the dashboard, the outside accounts, the legal texts and an independent security review are missing |
| Anything that must stop at once? | No. Nothing is merged or deployed |

## 2. Test results

Measured on 2026-12-25 on one machine with four processor cores.

| Check | Result | Notes |
| --- | --- | --- |
| Conventions (`tools/verify.py`), secrets, locked restore with the vulnerability audit, format, Release build without warnings | Passed | |
| Architecture tests | 7 of 7 passed | |
| Domain tests | 531 of 531 passed | |
| Application tests | 433 of 433 passed | |
| Integration tests, with authorization, migrations, database rights, contract, concurrency and lifecycle | 1,102 of 1,114 passed in the full run, **12 failed and then passed alone** | All 12 failed with the same message: the machine's limit for watched files was reached, because several test runs were going at once. So `check.sh` ended with 1 here. Its last step, a count of test results, did not run |
| "Backend standards" on GitHub | Passed on the last commit of all 23 pull requests | For `169b799` on 2026-12-24 |
| Contract of Module 1 | Unchanged | 32 operations compared with `main` |
| Module 1 on the new database | Passed | All 476 integration tests of `main`, with the code of `main`, against migrations 001 to 043. 106 of them needed a second run for the same machine limit |
| Upgrade from Module 1 | Passed | 50,000 accounts, no account changed |
| Speed, 20,000 people, four servers, 40 readers | Passed: 95 of 100 within 157 ms, half within 28 ms, slowest 597 ms | The target is 500 ms. The day before it was 79, 16 and 297 ms, so the figures move with the machine |
| Six temporary tests for suspected faults | All six faults confirmed | R4 to R8 and R18 |

### Not tested, and why

| Kind | What |
| --- | --- |
| Tested with stand-ins only | Google and Apple sign-in, Apple's notices, email, WhatsApp codes, Firebase phone alerts, photo storage, the map download |
| Needs outside accounts | Firebase, Cloudflare R2, Amazon SES or Resend, WhatsApp, Apple and Google credentials |
| Needs real phones | Phone alerts, a lost connection during a chat, sign-in and return to the app, photo upload over mobile data |
| Needs hosting like production | Speed, several servers behind one address, WebSockets, about 185 database connections for each server, backup and restore |
| Not tested at all | Migrating a real copy of production, a rollback, use over many days, the dashboard and the app, which do not exist |
| Not done | An independent security review and a penetration test |

The speed figures come from a local machine. They say nothing certain about production.

## 3. Who sees what

What other app users see of a person in each state. It comes from reading the code and from `VisibilityTests`, which open every reading address of the contract.

| State | Lists, search, first screen, details | Saved items | Their plans, listings, sessions | Private chat | Live updates and alerts |
| --- | --- | --- | --- | --- | --- |
| Active, hidden from People | Not in People or WE CAN NOW | Entry without a title | Their public plans stay | Goes on | Yes |
| Blocked, either way | Nothing | Entry without a title | Nothing | Closed for writing, history stays. **R18:** the new name shows | None between the two |
| Suspended or banned | Nothing | Entry without a title | Nothing | No new messages reach the person | Sessions ended, none sent |
| Deactivated or waiting for deletion | Nothing | Entry without a title | Hidden or cancelled (C25) | Name and photo hidden | None |
| Deleted | Nothing | Entry without a title | Removed | The other person keeps the chat, without a name | None |
| No birth date, or under 18 | Nothing | Entry without a title | Nothing | Discovery refuses the person | None |
| Not a member of a private community or plan | Only what the owner made public | — | No posts, members or hidden meeting place | — | None |

| Role | May | May not |
| --- | --- | --- |
| Staff | Read cases, warn, remove content, suspend up to 90 days, check photos and listings | Ban, lift a ban, decide about themselves, their own connections (R19) or other staff |
| Manager | The same, and ban, lift a ban, invite and remove staff | Decide about themselves. Use the switches (R13) |
| App user | Nothing of this. The routes for staff ask for another sign-in | — |

## 4. Outside services and secrets

| Service | For | State |
| --- | --- | --- |
| Hosting with PostgreSQL 16 or later and WebSockets | Everything | Not chosen |
| Cloudflare R2, private bucket | Photos | Built, account missing |
| Firebase | Phone alerts | Built, project missing |
| Amazon SES or Resend | Codes, notices, staff alerts | Resend built, SES not (R22) |
| WhatsApp | Codes for phone numbers | See the Module 1 documents, account missing |
| Google and Apple developer accounts | Sign-in, stores | Owner |
| Download of the map data | Places | Built, never run with the real file |
| Monitoring and alarms | Noticing a failure | Missing. There is no health address and no metrics |

Secrets stay in the secret store of the hosting. The fingerprints of [section 6 of the review](MODULE_2_REVIEW.md#6-proposal-returning-after-a-ban) need a key of their own.

## 5. The admin dashboard

It does not exist, and C21 wants it before launch. The backend offers 40 operations for staff. Minimum for the launch:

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

## 8. Before the merge

- [ ] The owner approves the plan
- [ ] Steps B1 to B4, and the others if they come before the merge
- [ ] Every requirement page says the new decisions
- [ ] The full check passes on the last commit, here and on GitHub
- [ ] Final review of the whole branch (Phase C)
- [ ] The owner's explicit approval to merge

## 9. Before the public launch

- [ ] Every P1 and P2 finding is closed or accepted by the owner in writing
- [ ] Independent security review, and its findings closed
- [ ] Dashboard and app finished, and tested on real iPhones and Android phones
- [ ] Every service of section 4 connected and tried
- [ ] Speed test and restore from a backup on the real hosting
- [ ] Staff named and trained, somebody on call day and night, the child safety contact named
- [ ] Support address, legal texts and both web pages published
- [ ] Lists of interests, languages, categories, skills and banned words read by a person who speaks both languages
- [ ] The first import of Places looked at
- [ ] The emergency numbers called and checked

The other steps for operators are in [LAUNCH_CHECKS.md](LAUNCH_CHECKS.md#before-launch).

## Rollout, recovery and rollback

Rehearsed on 2026-12-25 on a private copy of a Module 1 database with 50,000 made-up accounts. It has to be repeated on a copy of the real database, on the real hosting, before it is used there.

**Before.** Back up the database, restore the backup into a new database, and compare the number of accounts. Keep all seven switches off.

**Rollout.**

1. Apply the migrations after the last one that ran, in order. For a Module 1 database these are 020 to 051. Each runs in one transaction. Set `lock_timeout` in the session, because not every migration sets it.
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

## 10. Merge order

Every pull request builds on the one before. All were open and without conflicts, with "Backend standards" passed on their last commit, on 2026-12-25.

| Order | Pull requests | Content |
| --- | --- | --- |
| 1 | 36, 37, 38 | Profile and areas, block and report, shared parts |
| 2 | 39, 40 | Connections, chat |
| 3 | 41, 42, 43 | Staff, moderation, photos |
| 4 | 44, 45, 46 | People, WE CAN NOW, Activities |
| 5 | 47, 48, 49, 50 | Communities, posts, Events, covers |
| 6 | 51, 52, 53, 54 | Places, places in plans, Opportunities, applications |
| 7 | 55, 56, 57, 58 | Phone alerts, first screen, search, launch checks |
| 8 | This review, then B1 and the next ones in order | Corrections |

After each merge, the next pull request gets `main` as its base, and its check has to pass again. Merging a part of the stack leaves known P1 findings on `main`, so the whole stack should go in together, after the corrections. The switches stay off in any case.
