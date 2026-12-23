# WeCan backend

The solution contains four production projects, architecture tests and API integration tests. Start with the [GetCurrentUser reference](docs/get-current-user.md) and [PostgreSQL rollout decision](docs/decisions/0001-profile-storage.md). For local hosting, configure Authentication__Authority with your HTTPS identity provider and Authentication__Audience with the API audience. The host rejects missing configuration. Tests use synthetic identity metadata in memory.

For registration, read the [requirements](docs/features/registration/REGISTRATION_REQUIREMENTS.md) and [Identity migration decision](docs/decisions/0002-identity-storage.md) before applying migrations. The new credential columns require narrower database grants. The anonymous registration endpoints are `POST /api/v1/registration/start`, `/verify-otp` and `/resend-otp`. Start and resend accept an optional `Idempotency-Key` header (1 to 128 letters, digits, hyphens or underscores, such as a UUID per tap) so a retried request replays the first response instead of sending another code. They need ConnectionStrings__WeCanRegistration for the least-privilege role in [tools/sql/registration-role.sql](tools/sql/registration-role.sql), and Registration__VerificationKey with at least 32 random bytes in base64 from a secret store. The host rejects either one missing. For development, set Resend__ApiKey and Resend__From to send real codes through Resend. Without a key no email is sent and the endpoint answers 503 delivery_unavailable. The host refuses a Resend key in Production, which will use Amazon SES. Run `bash tools/local-db.sh setup` once to create a private development database in `.local/postgres` (Unix socket only, no TCP port) and fill `.env`, then `bash tools/run-local.sh` to start the API on http://127.0.0.1:5080. After pulling a new migration, run `bash tools/local-db.sh reset` to rebuild the development database; `.env` values are kept. See [.env.example](.env.example) for every setting. The protected steps that follow verification are described in [PROFILE_STEPS.md](docs/features/registration/PROFILE_STEPS.md) and, for consents and account creation, [COMPLETION.md](docs/features/registration/COMPLETION.md). Account creation needs ConnectionStrings__WeCanAccounts for the role in [tools/sql/accounts-role.sql](tools/sql/accounts-role.sql). Password creation and changes require the [offline blocklist](docs/decisions/0002-identity-storage.md#password-screening): the API does not start without Identity__PasswordBlocklistPath. The local setup writes a small development list and placeholder policy documents. Expired sign-up data is removed every 15 minutes through ConnectionStrings__WeCanCleanup, see [CLEANUP.md](docs/features/registration/CLEANUP.md). Start, resend and verify also use limits shared by all servers through ConnectionStrings__WeCanLimits, and forwarded client addresses are believed only from the proxies in ForwardedHeaders__KnownProxies or ForwardedHeaders__KnownNetworks, see [SHARED_LIMITS.md](docs/features/registration/SHARED_LIMITS.md). Unhandled failures return 503 service_unavailable with Retry-After when temporary and 500 server_error otherwise, logged once without messages, see [ERRORS.md](docs/ERRORS.md). WeCan's own token server (OpenIddict, decision 0003) is off unless TokenServer__Enabled is true, and then refuses to start without its keys, issuer, app return addresses and the ConnectionStrings__WeCanTokens and ConnectionStrings__WeCanTokenClients roles, see [TOKEN_SERVER.md](docs/features/login/TOKEN_SERVER.md). With it on, the app signs in through the sign-in page at `/connect/authorize`, which also needs ConnectionStrings__WeCanSignIn for the role in [tools/sql/signin-role.sql](tools/sql/signin-role.sql), see [SIGN_IN.md](docs/features/login/SIGN_IN.md). Each sign-in is a device session, at most five per account, ended after 30 days unused or 90 days in all, which needs ConnectionStrings__WeCanSessions for the role in [tools/sql/sessions-role.sql](tools/sql/sessions-role.sql), see [SESSIONS.md](docs/features/login/SESSIONS.md). The API accepts those WeCan access tokens on `/api/v1/users/me` and checks the device session on every request, see [ACCOUNT_TOKENS.md](docs/features/login/ACCOUNT_TOKENS.md). With the `sessions:manage` scope the app can list and sign out its devices under `/api/v1/sessions`, and each new sign-in is emailed to the account, see [MANAGE_DEVICES.md](docs/features/login/MANAGE_DEVICES.md). Phone verification codes go out over WhatsApp only, within a daily message cap the owner sets; without WhatsApp__AccessToken nothing is sent, see [WHATSAPP.md](docs/features/registration/WHATSAPP.md) and [decision 0004](docs/decisions/0004-whatsapp-delivery.md). Sign-up accepts a mobile number with `method` `phone`; the code arrives on WhatsApp and the account stores the verified number, see [PHONE_REGISTRATION.md](docs/features/registration/PHONE_REGISTRATION.md). The sign-in page accepts that number or an email address with the password, see [PHONE_SIGN_IN.md](docs/features/login/PHONE_SIGN_IN.md). A forgotten password is reset under `/api/v1/password-reset` with a code sent to that email address or number; every device is then signed out. It needs ConnectionStrings__WeCanPasswordReset for the role in [tools/sql/password-reset-role.sql](tools/sql/password-reset-role.sql), see [PASSWORD_RESET.md](docs/features/login/PASSWORD_RESET.md). With Google__ClientId and Google__ClientSecret set, the sign-in page also offers "Continue with Google": a linked account signs in, and a new person is sent to the app with a one-time `registration_code`, redeemed at `POST /api/v1/registration/provider-handoff` with the PKCE verifier, and signs up without a password. It needs ConnectionStrings__WeCanExternalSignIn for the role in [tools/sql/external-signin-role.sql](tools/sql/external-signin-role.sql), see [GOOGLE_SIGN_IN.md](docs/features/login/GOOGLE_SIGN_IN.md).

The [protected registration steps](docs/features/registration/PROFILE_STEPS.md) describe how a verified applicant saves personal details, selects a username and resumes a draft with `GET /api/v1/registration/progress`. Existing 1C installations need migration 007 and the [additional registration grants](docs/features/registration/PROFILE_STEPS.md#rollout-and-rollback) before switching binaries.

## Starting a feature

Use the [feature template](docs/FEATURE_TEMPLATE.md) and [coding standard](docs/CODING_STANDARD.md). A short agent prompt is enough to start.

> Implement <feature name> using docs/FEATURE_TEMPLATE.md and docs/CODING_STANDARD.md. The intended outcome is <what the user should be able to do>.

## Repository map

| Folder | Contents |
| --- | --- |
| [src](src) | API, application, domain and PostgreSQL infrastructure |
| [tests](tests) | Unit, architecture and API integration tests |
| [contracts](contracts) | Reviewed OpenAPI snapshot |
| [docs](docs) | [Engineering standard](docs/CODING_STANDARD.md), feature guide, decisions and release checklist |
| [tools](tools) | Local and CI verification scripts |
| [.github](.github) | Workflows and [PR template](.github/PULL_REQUEST_TEMPLATE.md) |

Build output goes to the ignored `.artifacts/` directory. SDK and package settings stay at the root so they apply to every project.

## Run the same checks as CI

Use Bash, PostgreSQL server tools (pg_config, initdb, pg_ctl and psql) on macOS or Linux as a non-root user, Python 3.9+, Gitleaks 8.30.1 and the exact SDK in global.json. Install that SDK side by side with any existing versions. From the repository root run

```sh
bash tools/check.sh
```

The command exits on failure. It scans the backend working directory for secrets, checks project membership and lock files, restores locked dependencies with transitive auditing, verifies formatting, builds Release with warnings as errors and runs tests. Keep NuGet network access available. Only use isolated test configuration. The scanner covers the current backend tree, not Git history.

- Architecture tests check explicit project references, compiled dependencies, selected I/O restrictions, mutable static fields and public nonvirtual async method naming. Domain and Application currently have no external packages. Extending these boundaries requires a reviewed decision and updated tests.
- Host tests verify the bearer challenge, issuer, audience, signature, expiration, startup validation and absence of anonymous endpoints. An intentional public endpoint needs a narrow reviewed exception with negative tests.
- The OpenAPI test compares JSON structurally against contracts/openapi.json. For an intentional change, inspect the generated document in test output, review the diff and update the baseline in the same PR. A new baseline does not establish backward compatibility.
- For a dependency update, edit Directory.Packages.props, run `dotnet restore WeCan.slnx --force-evaluate` at the repository root, review lock file changes and rerun the gate. The explicit Microsoft.Bcl.Cryptography pin addresses GHSA-jhxf-6qff-p2jg.
- Missing mandatory suites, zero-test reports and skipped tests fail the gate. All four test suites must run. Each operation needs a named policy, matching application handler and executed success and denial integration tests. The test script applies migrations to a private, temporary PostgreSQL cluster.

## Merging into main

Use a pull request for every change. Keep it up to date, resolve review threads and wait for both required checks. The [main ruleset](https://github.com/prashishhh/WeCan-Backend/rules/29966430) has no bypass list.

- **Backend standards** runs [the backend quality workflow](.github/workflows/backend.yml) for everyone.
- **Owner approval** passes for PRs authored by the repository owner. For any other author, including bots, the owner must submit an approving review on the current commit. A new commit requires a fresh review. Comments do not count as approvals.

The [owner workflow](.github/workflows/owner.yml) runs trusted default-branch code and reads live GitHub reviews. A [review event](.github/workflows/review-event.yml) triggers recalculation after submissions or dismissals, including fork reviews. Allow time for Actions to finish. If a status is missing, run Evaluate owner approval from main in Actions. For PRs sharing a commit all must satisfy the policy. Keep workflow changes under review. Do not authorize others to publish statuses or alter checks unless trusted to administer this policy.

This owner-review policy supersedes the independent-review requirement for owner-authored PRs while the team is solo. Revisit it when adding maintainers.

Reviewers remain responsible for business logic placement, ownership and privacy checks, license review, migration safety, threat modeling and release evidence. Complete the [release scorecard](docs/architecture/release-scorecard.md) separately. A green build cannot certify those decisions.
