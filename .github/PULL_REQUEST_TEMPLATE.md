## Backend change

- What behavior changes and why?
- Which feature, issue and architecture decision does this implement?
- Link the operation, handler, named policy and passing SuccessAsync and DeniedAsync cases. Explain any departure from GetCurrentUser.
- Which files or generated artifacts deserve special review?

## Risk and compatibility

- Who may perform the action, on which records and fields? Which denied cases were tested?
- What changes in OpenAPI, supported clients, dependencies, configuration or sensitive data?
- How will schema changes, backfills, deployment order and rollback be handled?

## Verification

| Check | Command or evidence | Result or reason skipped |
| --- | --- | --- |
| Locked restore, formatting and Release build | | |
| Unit and architecture tests | | |
| Integration, authorization and migration tests | | |
| OpenAPI compatibility and security scans | | |

## Review

- Remaining risks, exceptions and follow-up owners
- Affected feature owners and outstanding risks
- Confirm Backend standards and Owner approval pass on the current revision. For PRs by anyone else, request approval from the repository owner after the last push.
