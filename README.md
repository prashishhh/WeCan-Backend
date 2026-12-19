# WeCan backend

The solution contains four production projects, architecture tests and API integration tests. Start with the [GetCurrentUser reference](docs/get-current-user.md) and [PostgreSQL rollout decision](docs/decisions/0001-profile-storage.md). For local hosting, configure Authentication__Authority with your HTTPS identity provider and Authentication__Audience with the API audience. The host rejects missing configuration. Tests use synthetic identity metadata in memory.

## Run the same checks as CI

Use Bash, PostgreSQL server tools (pg_config, initdb, pg_ctl and psql) on macOS or Linux as a non-root user, Python 3.9+, Gitleaks 8.30.1 and the exact SDK in global.json. Install that SDK side by side with any existing versions. From the repository root run

```sh
bash check.sh
```

The command exits on failure. It scans the backend working directory for secrets, checks project membership and lock files, restores locked dependencies with transitive auditing, verifies formatting, builds Release with warnings as errors and runs tests. Keep NuGet network access available. Only use isolated test configuration. The scanner covers the current backend tree, not Git history.

- Architecture tests check explicit project references, compiled dependencies, selected I/O restrictions, mutable static fields and public nonvirtual async method naming. Domain and Application currently have no external packages. Extending these boundaries requires a reviewed decision and updated tests.
- Host tests verify the bearer challenge, issuer, audience, signature, expiration, startup validation and absence of anonymous endpoints. An intentional public endpoint needs a narrow reviewed exception with negative tests.
- The OpenAPI test compares JSON structurally against contracts/openapi.json. For an intentional change, inspect the generated document in test output, review the diff and update the baseline in the same PR. A new baseline does not establish backward compatibility.
- For a dependency update, edit Directory.Packages.props, run `dotnet restore WeCan.slnx --force-evaluate` at the repository root, review lock file changes and rerun the gate. The explicit Microsoft.Bcl.Cryptography pin addresses GHSA-jhxf-6qff-p2jg.
- Missing mandatory suites, zero-test reports and skipped tests fail the gate. All four test suites must run. Each operation needs a named policy, matching application handler and executed success and denial integration tests. The test script applies migrations to a private, temporary PostgreSQL cluster.

## Require the check on GitHub

The [workflow](.github/workflows/backend.yml) runs on every pull request without path filters, merge queues, main pushes, manual runs and weekly schedules. A workflow file alone cannot prevent direct pushes or enforce review.

1. Once the repository is hosted, run the workflow successfully and identify the **Backend standards** job from GitHub Actions.
2. Assign actual maintainers with write access in .github/CODEOWNERS. Cover /AGENTS.md, /CLAUDE.md, /src/, /tests/, /tools/, /check.sh, /.github/, /CODING_STANDARD.md and /docs/architecture/release-scorecard.md. Include the ownership file itself. Verify reviewer assignment on a sample PR.
3. Create an active [branch ruleset](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets) for main with no routine bypass. Require pull requests, code owner review, at least one independent approval, stale approval dismissal and approval after the last push. Block force pushes and deletions.
4. Require **Backend standards** from the GitHub Actions source, with an up-to-date branch or merge queue. Protect changes to the workflow, tests, policy, scanner configuration and baseline through owner review. Where available, mandate an organization-controlled workflow independent of PR changes.
5. Verify on a disposable PR that adding a System.IO.File call to Domain fails and blocks merging. Confirm direct pushes are restricted. Revert the probe. Verify a clean PR can merge only after review.

Reviewers remain responsible for business logic placement, ownership and privacy checks, license review, migration safety, threat modeling and release evidence. Complete the [release scorecard](docs/architecture/release-scorecard.md) separately. A green build cannot certify those decisions.
