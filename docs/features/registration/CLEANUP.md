# Registration 1F-1 — cleanup and security events

## Cleanup job

The API runs a cleanup pass when it starts and then every 15 minutes (`RegistrationRetention`). Each pass uses the dedicated `wecan_cleanup` database role from [cleanup-role.sql](../../../tools/sql/cleanup-role.sql). That role can read only ids and deadlines and delete expired rows; it cannot read addresses, names, codes, token verifiers or accounts, and it cannot change any row.

| Record | Removed when (database clock) | Why it is kept until then |
| --- | --- | --- |
| Draft, with its codes, tokens and consent decisions | 1 hour after the 24-hour deadline | Never while a request could still treat it as live. |
| Registration token of a live draft | 1 hour after it expires | Expired tokens are never valid again. |
| Code of a live draft | Not removed separately | Resuming a draft finds it through its codes. Removed with the draft. |
| Code not linked to a draft | 1 hour after it expires | Reserved for later recovery flows. |
| Send record | 25 hours after sending | The daily send limit looks back 24 hours, so limits survive cleanup. |
| Idempotency record | 1 hour after its 24-hour expiry | Replays stay available for the whole documented window. |
| Security event | 180 days after it was recorded | The retention period in the requirements. |
| Provider sign-in ticket | 1 hour after its 5-minute expiry | Expired tickets are never valid again ([GOOGLE_SIGN_IN.md](../login/GOOGLE_SIGN_IN.md)). |
| Sign-up handoff code | 1 hour after its 2-minute expiry, or with its draft | Expired codes are never valid again. |
| Link offer | 1 hour after its 5-minute expiry | Expired offers are never valid again ([PROVIDER_LINKING.md](../login/PROVIDER_LINKING.md)). |
| Deletion choice | 1 hour after its 5-minute expiry | Expired choices are never valid again ([ACCOUNT_DELETION.md](../users/ACCOUNT_DELETION.md)). |
| Reactivation choice | 1 hour after its 5-minute expiry | Expired choices are never valid again ([ACCOUNT_DEACTIVATION.md](../users/ACCOUNT_DEACTIVATION.md)). |
| Apple refresh token of an Apple ID linked to no account | 25 hours after it was kept | A new person's token waits as long as a sign-up could still finish. The role sees only the Apple subject and time, never the token. |

Each batch removes at most 1,000 rows in its own short transaction, and a pass stops after 100 batches per kind of record, so a backlog never holds long locks. Each batch first tries a transaction-level advisory lock (`wecan:registration-cleanup`). A server that finds it taken stops its pass, so several servers never repeat each other's work, and a lock can never be left behind. A failed pass is logged with the exception type only and retried at the next interval; it never stops the API. The cleanup pool holds at most two connections. `RegistrationCleanup:Enabled=false` turns the job off; only the test hosts use it, and production must leave it unset.

## Security events

Registration writes one row to `user_security_events` in the same transaction as the action, so an event exists exactly when the action committed:

| Event type | When |
| --- | --- |
| `registration.started` | A code was sent for a new draft. |
| `registration.code_rejected` | A wrong code was entered for a live draft. |
| `registration.verified` | A code was accepted and a registration token issued. |
| `registration.completed` | An account was created. The only event with an account id. |

Events hold the type, the time and, for completion, the account id. No address, name, code, token, draft id or network address is stored. Migration 009 refuses free-text event types, so personal data cannot be written there by mistake. The registration and account roles may insert events but cannot read, change or delete them. Rate-limited requests are not stored as rows, because an attacker could otherwise fill the table; they are visible in the application logs.

## Rollout

Apply [009](../../../src/WeCan.Infrastructure/Migrations/009_registration_retention.sql) after 008. It adds a constraint marked `NOT VALID`, so existing rows are not scanned or locked for long. Create `wecan_cleanup` with the role script, apply the new event grants from the registration and account role scripts, and set `ConnectionStrings:WeCanCleanup` from the secret store. The API refuses to start without it.
