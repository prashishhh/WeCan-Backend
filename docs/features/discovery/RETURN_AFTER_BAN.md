# Returning after a ban, and how long records are kept

A banned person can delete their account, which frees their email address, phone number and Google or Apple account. Without this page's rules they could sign up again the next minute. It follows decision C41 of the [requirements](DISCOVERY_REQUIREMENTS.md) and closes findings R7 and R20 of the [Module 2 review](MODULE_2_REVIEW.md).

**It is off until the owner switches it on.** A lawyer has to confirm it first, see [before launch](#before-launch). While it is off, nothing is kept and nothing is compared.

## The rules

- Only a **permanent ban** counts. A suspension, a lifted ban and an ordinary deletion leave nothing behind (tested).
- When the deletion of a banned account completes, the backend keeps a **keyed code** of each *verified* contact: the Google or Apple account, the email address and the phone number. It never keeps the contact itself.
- The codes go **two years after the completed deletion**. The time is configurable.
- They go at once when the ban ends.
- A match **never bans anybody**. It stops a sign-up until a manager looked at it, or only leaves a note for staff.
- No device, network address, installation, name, birth date or photo is kept or compared.

| What matches | What happens |
| --- | --- |
| The Google or Apple account | The sign-up stops with `review_required` |
| The email address | The same |
| Only the phone number | **Nothing for the person.** The account opens and works. Staff get a note, because numbers in Nepal are given to new people |

The comparison comes after the new person proved that the contact is theirs, at the very last step of the sign-up. So nobody can find out about somebody else's contact. The answer says that the team has to look at the sign-up, and nothing about an earlier account.

## Operations

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| CompleteRegistration | `POST /api/v1/registration/complete` | The person who signs up | 409 `review_required` with `reviewStatus`: `none`, `waiting` or `refused` |
| RequestSignUpReview | `POST /api/v1/registration/review` `{"explanation"}` | The same | 202, also when one waits already |
| GetSignUpReview | `GET /api/v1/staff/sign-up-reviews/{reviewId}` | Staff | 200 what matched, the ban and who set it, the explanation, `accountId` for a note |
| DecideSignUpReview | `POST /api/v1/staff/sign-up-reviews/{reviewId}/decision` `{"answer", "reason"}` | Manager, with a recent code | 204 |

| Status and code | Meaning |
| --- | --- |
| 400 `invalid_input` | The explanation is empty or longer than 1,000 characters; for staff, `field` names what is wrong |
| 401 `verification_required` | The sign-up token is missing, expired or used |
| 403 `forbidden`, `confirmation_required`, `conflict_of_interest` | As for every decision about a ban, see [REPORT_REVIEW.md](REPORT_REVIEW.md#errors) |
| 404 `not_found` | Nothing waits here any more |
| 409 `review_not_needed` | Nothing stops this sign-up |
| 409 `review_refused` | A review was refused in the last 30 days |
| 409 `other_person_needed` | The caller set the ban, and another manager can answer |

## What a manager decides

A match waits in the [waiting list](REPORT_REVIEW.md#the-waiting-list) as `sign_up_review`, for 24 hours like an ordinary report.

| Answer | Effect |
| --- | --- |
| `different_person` | The contact belongs to somebody else now. The code of what matched is removed, and the person can sign up. The ban stays |
| `match_stays` | A stopped sign-up stays stopped. The person can ask again after 30 days |
| `ban_ends` | The ban ends, and everything kept about it is removed |

- This is also the **appeal** of somebody whose account is gone. Whoever set the ban leaves it to another manager, if the team has one.
- No answer changes the new account of a note. To act on that account, a manager uses its own page with a reason of its own.
- The person learns the answer when they finish a sign-up again with the same contact. No message is sent, because the contact would have to be stored for it.
- For a recycled phone number the usual answer is `different_person`. The note then never comes back.

Every answer and every opened match joins the record of staff actions.

## How it is built

- The code is HMAC-SHA256 with the key `BanRecords__Key`, which is used for nothing else and lives in the secret store, never in the database. Phone numbers are few enough to try them all against a plain hash, so the key is what protects them.
- The deletion job writes the codes in the transaction that removes the contacts. The sign-up asks after its new account took the contact, in its own transaction. So no sign-up slips in between the two.
- Ending a ban removes the codes through a database trigger, whichever way it ends.
- No role can read a code. The sign-up role asks a function whether codes match. The deletion role gets the contacts of banned accounts only. The staff role sees the kind of contact. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this.

| Setting | Meaning |
| --- | --- |
| `BanRecords__Enabled` | `false` unless set |
| `BanRecords__Key` | At least 32 random bytes in base64, other than `Registration__VerificationKey`. The API does not start with a weak or shared key |
| `BanRecords__KeptForMonths` | 24 unless set, from 1 to 60. A change counts for deletions from then on |

A lost or replaced key makes every kept code useless. Nothing breaks, but those people are no longer recognized.

## Data

Migration `049_return_after_ban.sql` only adds:

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| `ban_records`, `ban_identifiers`: which ban, the kind of contact, its code | Recognizing a banned person | Nobody sees a code; staff see the kind | Two years after the deletion, or the end of the ban |
| `sign_up_reviews`: what matched, the explanation, the answer | Deciding about a match | Staff | The explanation 12 months after the answer; the rest with the ban record, or with the new account |

An hourly job removes what is due, also while the feature is off.

### Older records

Finding R20: some records had no end. They have one now, removed by the same hourly job:

| Record | Kept until |
| --- | --- |
| A closed report, with who reported whom | Two years after it was closed. Its note and copy still go after 12 months |
| An ended suspension or ban | Two years after it ended |
| A suspension or ban of a deleted account | Two years after the deletion, or as long as its codes are kept |

An open report and a restriction in force always stay.

The **record of staff actions** has no end yet. The database lets nobody change or delete it, which protects it from the team itself. It names people by an identifier only, but the reason is free text. The same holds for the empty shell of a report case, which the record refers to. How long an audit record has to be kept is a question for the lawyer, and a limit needs its own change afterwards. Until then, the staff guide has to say: write no names or contacts into a reason.

## Limits

- Somebody with a new address, a new number and a new Google account gets in. Preventing that needs identity documents or tracking of devices, and neither is used.
- Accounts that were deleted before this was switched on are not recognized.
- Linking an old Google or Apple account to an account that exists already is not compared.
- An address with dots or a `+` part counts as its own address, as everywhere in the backend.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. To try it, set `BanRecords__Enabled=true` and a key from `openssl rand -base64 32` in `.env`. The 30 days of a deletion make the whole way slow by hand; the integration tests move the clock.

Apply the migration together with the scripts for `wecan_accounts`, `wecan_account_deletion` and `wecan_moderation` in `tools/sql`.

## Before launch

1. A lawyer in Nepal confirms the legal ground, the two years, and the same for people in the EU if the app is offered there.
2. The privacy policy says in plain words that after a permanent ban protected codes of the verified contacts are kept for two years to prevent a return, and how to object. Google Play allows keeping data for security and fraud prevention when people are told. Apple asks apps to name what stays after a deletion.
3. The account page and the deletion texts say the same.
4. The key is made in the secret store of production, with a backup, and nobody on the team can read it.
5. Then the owner sets `BanRecords__Enabled=true`.
