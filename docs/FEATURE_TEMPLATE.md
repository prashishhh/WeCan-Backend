# Backend feature template

Give the agent a feature name and the result you want. For example,

> Implement RegisterUser using docs/FEATURE_TEMPLATE.md and docs/CODING_STANDARD.md. An authenticated person should be able to create a WeCan profile once. Clarify unresolved registration rules before coding.

This illustrates a request. It does not establish registration requirements. Replace the feature and outcome for the next task.

## 1. Fill in the brief

**Agent or developer:** Fill this in within the task, issue or PR. Leave this shared file unchanged. Infer routine details from the codebase. Ask only about missing decisions that affect behavior, security, data ownership or compatibility.

| Decision | What to record |
| --- | --- |
| Feature | Operation, actor, intended outcome and explicit exclusions |
| Existing behavior | Relevant files, schema, policies, tests and approved decisions |
| Access | Who can act, on which records and fields, and who must be denied |
| Contract | Route or trigger, inputs, validation, output fields, errors and side effects |
| Data | Reads, writes, sensitive fields, constraints, migration and rollback |
| Acceptance | Observable success, denial and edge cases with expected results |
| Open questions | Decisions that need the owner and what can proceed independently |

For registration, distinguish creating credentials at an identity provider from provisioning a local profile. Confirm who verifies identity, what fields are required and what retries should return. Check the [profile storage decision](decisions/0001-profile-storage.md) and [existing schema](../src/WeCan.Infrastructure/Migrations/001_users.sql) before proposing a new table. Do not assume a public endpoint, password storage or a new provider.

## 2. Verify before editing

1. Read the [coding standard](CODING_STANDARD.md), [GetCurrentUser reference](get-current-user.md) and relevant [decisions](decisions). The standard governs implementation. The reference demonstrates a working read operation.
2. Run `git status -sb`. Preserve unrelated work. Use an appropriate feature branch for code changes. Never push directly to main.
3. Trace the nearest feature from its route to its tests. Check names and signatures in the current checkout, including the [API contract](../contracts/openapi.json). Recheck after a context reset. Separate confirmed facts, proposals and unknowns.
4. Summarize the plan, affected paths, risks and tests. Respect requested approval checkpoints. If a decision blocks one part, continue independent work without guessing the answer.

## 3. Define acceptance tests

Translate each applicable row into a concrete test. Assert the response and any database or external effects.

| Given | When | Then |
| --- | --- | --- |
| Eligible caller and valid input | Operation runs | Expected result, permitted fields only, intended effects exactly once |
| Missing or invalid credentials | Protected route is called | 401, no private data or write |
| Wrong permission, owner or account state | Access is attempted | Documented 403 or concealed 404, no unauthorized effect |
| Invalid or forged fields | Request is submitted | Validation or safe rejection, no unauthorized changes |
| Duplicate or concurrent requests | Write is retried | Documented replay or conflict outcome, no duplicate effects |
| Cancellation, timeout or dependency failure | Operation is interrupted | Safe error or cancellation, recovery path for committed work |

Use synthetic identities and isolated data. For bug fixes, demonstrate that the regression test fails before the fix and passes afterward.

## 4. Implement only the layers needed

For each HTTP operation, use one name throughout. For example, RegisterUser maps to RegisterUserHandler and RegisterUserTests. Group files under `Features/<Feature>/<Operation>/` where applicable. For workers or internal changes, skip HTTP-specific work and test the actual entry point.

- **Domain** — Reuse existing entities and enforce invariants without HTTP or database dependencies.
- **Application** — Implement the operation and typed outcomes. Obtain identity from trusted context. Keep persistence and external service interfaces narrow.
- **Infrastructure** — Scope parameterized queries to authorized records. For writes, define transaction boundaries, uniqueness and retry behavior. Add a forward migration only if needed. Never edit an applied migration.
- **API** — Use a thin controller, a unique route name matching the OpenAPI operation ID, a registered named policy and the matching application handler. Map approved fields explicitly. Put CancellationToken last and pass it through. Register dependencies at startup.
- **Security** — Review sensitive data, abuse limits, logs and permissions. Never copy another feature's scope blindly. Keep raw exceptions and secrets out of responses. Follow the standard's review rules for public endpoints and new dependencies.
- **Tests** — Cover domain rules, handler outcomes and the real API with PostgreSQL where applicable. Run `SuccessAsync` and `DeniedAsync` in `<Operation>Tests` for each HTTP operation. See the [working integration tests](../tests/WeCan.Api.IntegrationTests/GetCurrentUserTests.cs).

## 5. Verify and hand off

Run from the repository root using the [documented prerequisites](../README.md).

```sh
bash tools/check.sh
git diff --check
git diff --cached --check
git status -sb
```

Inspect the full diff and untracked files. Review intentional OpenAPI changes for compatibility before updating the snapshot. Never weaken checks, change policy or introduce exceptions just to obtain a passing result. If a check cannot run, report the blocker and what remains unverified.

Use this handoff in chat or the [PR template](../.github/PULL_REQUEST_TEMPLATE.md).

- **Delivered** — Behavior, changed paths and a small example using synthetic data.
- **Decisions** — Assumptions, permissions, contract changes, migration and rollback.
- **Evidence** — Commands actually run, observed results, failed or skipped checks and acceptance cases covered.
- **Remaining work** — Unresolved decisions, risks, review needs and PR link if created.

Publish or merge only within the requested scope. Follow the [protected branch policy](../README.md#merging-into-main). Report local checks and GitHub checks separately. Never claim approval or completion without verifying it.
