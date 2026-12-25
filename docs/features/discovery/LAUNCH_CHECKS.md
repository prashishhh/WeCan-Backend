# Discovery D16 — launch checks

The last step looks at all seven features together: what a stranger can see, what a deleted account leaves behind, whether the screens stay fast, and whether the rules of security hold everywhere. The second part lists [what still has to happen before launch](#before-launch). Code cannot do those things.

## What was checked

| Check | Answers | Where |
| --- | --- | --- |
| Visibility | Does any screen show somebody it must not show? | `VisibilityTests.cs` |
| Deletion | What is left of a deleted account in the database? | `DeletionTraceTests.cs` |
| Speed | Do 95 of 100 reads answer within 500 ms with 20,000 people? | `Load/LoadTests.cs` |
| Security | Do the rules hold on every route and every table? | `ApiPolicyTests.cs`, `registration_checks.sql` |

All of them except the speed test run with every pull request.

### Visibility

`EveryScreen` takes every address that reads something in Discovery from the reviewed contract. A new screen is therefore part of the test as soon as it is in the contract. A person publishes an activity, an event and an opportunity, starts a WE CAN NOW session, and sends another person an invitation and a connection request. The other person looks and saves what they see. Then the first person becomes one of these, and every screen is opened again:

- blocked by the other person, or has blocked them;
- suspended, banned, deactivated, waiting for deletion or deleted;
- without a date of birth, or under 18.

Their name, texts, plans and photos are gone from every screen. Communities and chats are not part of this test, because they go on without the person. Tests of their own cover them. Two things remain, on purpose: the viewer's own saved items keep an entry without a title, so that it can be removed, and the viewer's own block list shows whom they blocked.

More tests of the same kind cover:

- somebody who chooses to be hidden, who leaves People and WE CAN NOW;
- what only members of a community may read, which no list, search, first screen, saved item or notification shows to others or to a past member;
- the chat and the meeting place of an activity, of which nothing is left for a person who left or was removed;
- a warning, which only the warned person sees and which hides nothing of theirs;
- the live connection, on which a removed member, a signed-out device and a person who blocked somebody hear nothing more of it (`LiveConnectionTests.cs`).

### Deletion

The test uses the account in every feature that a person can add something to, completes the deletion and searches every column of every table that can hold it for the account's username, email address, texts and identifier. The username is left in one place, and the bare identifier in a few:

| Left | Why |
| --- | --- |
| The empty account row, sessions, accepted documents and security events | Module 1 keeps them for a limited time ([ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md)) |
| The username alone, for 90 days | So that nobody takes over the name at once |
| The pair of a chat | The other person keeps their chat, without a name or a photo (C28) |
| The founder and the former owner of a community | The community goes on with an admin (C26), and so do its name and description |

A new table that keeps something of a person fails this test until the deletion covers it.

### Speed

The target is the one from the client's guide: 95 of 100 normal requests within 500 ms. The test fills a database with 20,000 people in all parts of Nepal, 30,000 activities, 8,000 events, 3,000 communities, 40,000 places, 8,000 listings and their chats. Four API servers then answer 40 people, who open 31 different addresses for one minute.

| Measured on 2026-12-24 | First run | After the changes below |
| --- | --- | --- |
| Requests a second | 58 | 72 |
| Half of the requests | 140 ms | 16 ms |
| 95 of 100 | 1,933 ms | 79 ms |
| Slowest single request | — | 297 ms |
| Slowest kind of address, 95 of 100 | 4,541 ms (`/activities?q=`) | 141 ms (`/people`) |

Two causes were found and removed:

- **PostgreSQL compiled queries that were cheap to run.** Its cost estimates for several lists are far too high, and above a limit it compiles a query first (JIT). That took longer than the query itself. The API now switches it off for all of its connections.
- **The lists asked for every record whether its author may be seen**, and only then took the first page. Activities, events, opportunities and WE CAN NOW now sort first and ask from the top, until the page is full. What they show is the same.

The API servers, the database and the test shared four processor cores, so production hardware should do better. The numbers do not replace a test on the real hosting, where the network and the size of the database server count. Only reads were measured. Sending photos and phone alerts depends on outside services.

To run it again (it takes about three minutes and needs a quiet machine):

```bash
dotnet build WeCan.slnx -c Release
WECAN_LOAD_TEST=1 bash tools/test-postgres.sh --filter "FullyQualifiedName~LoadTests" --logger "console;verbosity=detailed"
```

Without `WECAN_LOAD_TEST=1` the test does not exist, because the full check accepts no skipped test.

### Security

These rules are tested for every route and every table, also for the ones that come later:

- Every route needs a sign-in and a scope, unless it is on the reviewed list of open routes, and those have a rate limit.
- Every route that reads a body limits its size.
- Every database function that runs with the owner's rights fixes its search path and is closed to everybody but the roles it was granted to. No table is open to everybody.
- Each feature uses its own database role, and the checks list what that role may do.

Read by hand for this step:

- **Queries.** No value from a request becomes part of a query's text. What is put together are fixed pieces of the code.
- **Logs.** No log message carries a text, a contact, a search, a code, a link or an identifier of a person.
- **Caching.** Answers about a person are marked `no-store`.
- **Copying profiles.** Reading profiles one by one was limited only by the general 120 requests a minute. It is now [100 profiles and 60 pages of the list an hour](PEOPLE.md) for each person, and a wrong identifier counts too.

The review of the whole module, with its open findings, is in [MODULE_2_REVIEW.md](MODULE_2_REVIEW.md).

This is the builder's own review. The [coding standard](../../CODING_STANDARD.md) also asks for an independent one before launch.

## What could not be checked here

| Not tested | Why | How to test it |
| --- | --- | --- |
| Alerts on a real phone | Needs the Firebase project and the app | [PHONE_ALERTS.md](PHONE_ALERTS.md) |
| The real map data of Nepal | The download was not reachable | First import, [PLACES.md](PLACES.md#before-launch) |
| Photos in Cloudflare R2 | Needs the account | [PHOTOS.md](PHOTOS.md#setting-up-cloudflare-r2) |
| Speed on the real servers | The hosting is not chosen | The speed test above, against a copy of production |

## Before launch

### Decided or provided by the owner

| Needed | Details |
| --- | --- |
| The first staff member and the manager | [STAFF_ACCOUNTS.md](STAFF_ACCOUNTS.md) |
| The admin dashboard, which is a website of its own | [ROADMAP.md](../../ROADMAP.md#admin-dashboard-and-5e-deferred-built-last) |
| A support address, shown in the app | [SAFETY.md](SAFETY.md) |
| Terms, privacy policy and the `discovery` document, written and published. The privacy policy names Google and Apple for phone alerts and Cloudflare for photos. | [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#before-launch) |
| The lists of interests, languages, categories, skills and banned words, read once by somebody who speaks both languages | The page of each feature |
| The licence of OpenStreetMap, checked by a lawyer | [Decision 0008](../../decisions/0008-openstreetmap-places.md) |
| An independent security review | [CODING_STANDARD.md](../../CODING_STANDARD.md) |

### Set up by an operator

1. Database, as in the [rollout](MODULE_2_LAUNCH_READINESS.md#rollout-recovery-and-rollback): apply migrations 020 to 051, create the roles with `tools/apply-roles.sh`, and set the connection strings with their [pool sizes](../registration/SHARED_LIMITS.md#database-connections). A connection pooler in front of the database has to pass the startup option `jit=off` on, or set it itself.
2. Photos: the Cloudflare account with a private bucket.
3. Phone alerts: the Firebase project with its key.
4. Places: `Places__SourceUrl`, then look at the first import by category and district.
5. The hosting has to support WebSockets for the chat.

### On launch day

1. The staff member signs in and sees the empty queue.
2. The two people who test the app sign up, appear in People, chat, report each other and delete one account.
3. A manager [switches the features on](FEATURE_SWITCHES.md), one at a time. Within 15 seconds every server follows. The same switch closes a feature again, without a new release.
4. Watch the log for `Unhandled failure`, `Dependency unavailable` and `Shared rate limit`, and the staff queue for anything older than 24 hours (C22).
