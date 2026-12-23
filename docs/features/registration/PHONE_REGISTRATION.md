# Phone 3B — sign up with a phone number

Step 3B lets a person sign up with a mobile number instead of an email address. The code arrives on WhatsApp, through the sender and daily budget from [step 3A](WHATSAPP.md). Every later step is the one email sign-up already uses: personal details, username, consents, password and completion. Sign-in with a phone number is step 3C.

## What changes for the app

| Route | Phone behavior |
| --- | --- |
| `POST /start` | `{"method":"phone","phoneNumber":"+977 984-123-4567"}`. Answers 202 with `deliveryChannel` `whatsapp` and `maskedDestination` such as `+977 ******67`. Sending `email` with `phone`, or a phone number with `email`, is a 400. |
| `POST /resend-otp` | Sends a new code over the same channel as the draft. The number cannot be changed. |
| `POST /verify-otp` | Unchanged. A number that already belongs to an account answers `accountExists` and `signIn`, only after the code is right. |
| `POST /complete` | Creates the account with the verified number in `phone_number` and no email address. |

The number must be in international form with a plus sign and the country code. Spaces, dashes, dots and brackets are fine. Landlines, numbers without a country code, extensions and letters are refused with 400 `invalid_input`, before anything is stored or sent.

## Rules shared with email

- **No account discovery.** A new number, a registered number and a number with an unfinished draft get the same 202 response and the same code. Only after a correct code does the server say whether to continue or sign in.
- **Same limits.** 6 digits, 5 minutes, 5 wrong tries, 60 seconds between sends, 5 sends an hour and 10 a day per number, plus the per-address and per-installation limits. Every spelling of a number counts as the same number.
- **One account per number.** Verification and completion both check `phone_number`, and the unique index on that column decides a race between them. A number taken in between answers 409 `identity_conflict`.
- **Delivery failures look alike.** No WhatsApp configuration, a used-up daily budget and a provider failure all answer 503 `delivery_unavailable`, and the send still counts toward the number's limits. The app offers email, Google or Apple instead.

## What is not sent

- No welcome message after a phone sign-up. Every WhatsApp message is paid, and the app already shows the result.
- No new-device notice for accounts without an email address yet. Notices by WhatsApp would need their own approved template and budget decision.

## Data and grants

[013](../../../src/WeCan.Infrastructure/Migrations/013_phone_registration.sql) adds `delivery_channel` to `registration_idempotency`, so a retried phone start replays `whatsapp`. The column is nullable, so older binaries keep working during the rollout. A record without a channel came from an older binary and replays `email`.

[registration-role.sql](../../../tools/sql/registration-role.sql) now lets `wecan_registration` read `pending_registrations.method` and `users.phone_number`. Run these grants in each existing database before switching binaries:

```sql
GRANT SELECT (method) ON wecan.pending_registrations TO wecan_registration;
GRANT SELECT (phone_number) ON wecan.users TO wecan_registration;
```

Drafts and accounts needed no schema change. Migrations 002 and 003 already allow phone numbers in E.164 form.

## Rollback

Deploy the previous binary. Phone drafts that were started stay until the cleanup job removes them after 24 hours. Phone accounts already created remain valid; they can sign in once step 3C ships. Migration 013 and the two grants can stay.

## Tests

- Application: phone start stores the E.164 number and sends over WhatsApp; without WhatsApp it is unavailable after counting; bad numbers write nothing; spellings share an idempotency key; resend of a phone draft uses WhatsApp; a phone account gets no welcome.
- Integration on PostgreSQL: the full sign-up to an account with `phone_number` and no email; a registered number reaches `accountExists` only after verification, with the same start response; resend ends the earlier code; a retried start replays `whatsapp`; spellings share the send quota; refused inputs; a used-up daily budget answers 503; a number taken before completion answers 409.
