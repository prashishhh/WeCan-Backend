# WeCan backend engineering standard

Proposed v2 · ASP.NET Core · C# · Clean Architecture

This is the single source of truth for backend contributors, including AI agents. It covers the API, domain, persistence, integrations, workers and deployment. Frontend code is out of scope. Start with [the pull request checklist](#7-pull-request-and-release-gates). Use the [backend release scorecard](architecture/release-scorecard.md) when preparing a release.

The [backend enforcement guide](../README.md) distinguishes automated checks from human review. Use [GetCurrentUser](get-current-user.md) as the working reference for new operations. Add feature-specific test projects and decision records as needed. Apply feature-specific controls only when those capabilities exist.

**Must** indicates a merge or release requirement. **Should** indicates a default that can be changed with a reason in the pull request. Record exceptions to required controls with the risk, compensating control, approving owner, expiry and tracking issue. Do not ship a known authorization bypass or exposed credential.

### Solo maintainer exception

For main, the [owner review policy](../README.md#merging-into-main) takes precedence over requirements for an independent PR reviewer. The repository owner may merge their own PR once required checks pass and discussions are resolved. Every other author needs the owner's approval on the latest commit. Automated checks and separate release controls still apply. Revisit this exception when maintainers join.

## 1. Team conventions and decision ownership

- Start with one deployable API organized by feature. Add a worker, service boundary, shared library or framework only for a documented need. A new feature should follow the nearest compliant feature. If existing code conflicts with this standard, flag the discrepancy and limit corrections to the affected path.
- Use thin ASP.NET Core controllers as the default HTTP style. Use one application operation per business action. Avoid competing endpoint styles, generic CRUD base classes, mandatory mediator pipelines and parallel result types.
- Keep the same feature name across projects and tests. Prefer one public type per file. Use descriptive names such as GetBookingRequest, GetBookingHandler, BookingResponse and IBookingReader. Avoid catch-all Helpers, Managers and Utilities folders. Share code only when its semantics and lifecycle are shared.
- Record architecture changes under docs/decisions/NNNN-short-title.md. Include status, date, owner, context, alternatives, decision, tradeoffs, rollout and rollback. Obtain maintainer review before adopting new dependencies, changing a published contract incompatibly or introducing a new architectural pattern. Reference the decision in the PR.
- Keep each change focused. Separate unrelated refactoring and generated churn. The submitting engineer owns correctness, security and maintenance of all submitted code. An agent cannot approve its own changes or exceptions.

## 2. Project boundaries

Pin a supported, patched SDK in global.json. Keep solution-wide build settings in Directory.Build.props, package versions in Directory.Packages.props and formatting rules in .editorconfig.

```text
WeCan-Backend/
  WeCan.slnx
  src/
    WeCan.Api/               Controllers, HTTP contracts, policies, startup
    WeCan.Application/       Use cases, ports, typed outcomes
    WeCan.Domain/            Entities, value objects, invariants
    WeCan.Infrastructure/    PostgreSQL, migrations, provider adapters
  contracts/                 OpenAPI baseline and compatibility fixtures
  tests/
    WeCan.Domain.Tests/        Domain invariants
    WeCan.Application.Tests/   Use case tests
    WeCan.Api.IntegrationTests/
    WeCan.ArchitectureTests/
  docs/decisions/
```

Inside `WeCan.Api`, `Program.cs` stays at the project root as the entry point. Code that belongs to one feature lives under `Features/<Feature>/`. Code shared by every feature, such as authorization policies, rate limits and the global exception handler, lives under `Common/`.

In every project, a file lives in the smallest folder that owns it. A type used by one operation, including a controller or background job that serves only that operation, goes in that operation's folder, such as `Features/Users/DeactivateAccount/`. A type shared by several operations of one feature stays directly under `Features/<Feature>/`. A group of shared types with one job gets its own folder, such as `Features/Registration/Delivery/` for sending codes and messages. Domain types belong to their feature and stay directly under `Features/<Feature>/`.

| Project | Allowed production project references | Enforced boundary |
| --- | --- | --- |
| Domain | None | No EF Core, HTTP, DI, network or file access |
| Application | Domain | No DbContext, HttpContext, MVC results or provider SDKs |
| Infrastructure | Application, Domain | Implement ports. Do not determine permissions or business rules. |
| Api | Application, Infrastructure for startup wiring only | Controllers may only call application operations. Never resolve a DbContext or expose entities. |

Group code under Features/FeatureName/OperationName inside each project where applicable. Keep domain entities under their owning feature. A feature must not access another feature's tables directly. Use its published application contract. Keep shared infrastructure such as database configuration outside feature folders.

Enable nullable references, implicit usings and SDK analyzers. Treat warnings as errors in owned code. Use PascalCase for types and methods, camelCase for parameters and locals, Async for asynchronous methods and CancellationToken last. Inject dependencies through constructors. Avoid service locators, mutable static state, async void, blocking waits and abandoned tasks. Propagate cancellation through database and HTTP operations.

Use DateTimeOffset for instants, explicit time zone identifiers for local scheduling and decimal with a currency code for money. Document rounding, limits and time semantics in the contract.

## 3. Identity and access

Treat the device, deep links, push payloads and all request fields as untrusted. Before implementation, document the protected data, permitted actors, trust boundaries, likely abuse and recovery steps for each sensitive workflow.

### Identity provider boundary

Use a maintained identity provider supporting OpenID Connect and authorization code with PKCE S256 for public clients. Register exact redirect URIs. Never rely on a distributed client secret. The API accepts access tokens for its audience. Keep token issuance and recovery with the identity provider unless a reviewed decision assigns those duties to the backend.

Require rotation with reuse detection or sender-constrained refresh tokens for public clients per [RFC 9700](https://www.rfc-editor.org/rfc/rfc9700.html#section-4.14). Define expiry, logout, session termination and revocation latency. Verify them against the provider. Require phishing-resistant MFA for administrators and recent authentication for sensitive actions. Enforce assurance and freshness on the server.

### API enforcement

- Configure a fallback policy requiring an authenticated principal. Review each anonymous endpoint explicitly. Validate token issuer, audience, lifetime and signature against trusted provider metadata. Reject ID tokens as API credentials. Use a stable internal identity mapped from issuer and subject.
- Enforce action, resource and field permissions for every read and write, including lists, exports, attachments and background jobs. Derive owner and organization membership from trusted context. Scope queries before materialization. Use explicit policies for delegated access. See [OWASP object-level authorization](https://owasp.org/API-Security/editions/2023/en/0xa1-broken-object-level-authorization/).
- Rate-limit costly and abuse-prone flows by relevant actor, network and destination. Bound request size, page size, upload size and processing time. Avoid account enumeration in login and recovery. Record security events without sensitive payloads.

## 4. Worked example — read a private booking

Illustrative contract for a future owner-only feature. The endpoint requires a read policy. The handler obtains the account ID from a verified caller abstraction. The request accepts only a booking ID. The application port exposes a scoped operation.

```csharp
public interface IBookingReader
{
    Task<BookingSummary?> FindOwnedAsync(
        Guid accountId, Guid bookingId, CancellationToken cancellationToken);
}
```

The EF Core adapter projects only the approved fields. The caller cannot supply accountId through the route, query or body.

```csharp
public Task<BookingSummary?> FindOwnedAsync(
    Guid accountId, Guid bookingId, CancellationToken cancellationToken) =>
    db.Bookings.AsNoTracking()
        .Where(b => b.Id == bookingId && b.OwnerId == accountId)
        .Select(b => new BookingSummary(b.Id, b.StartsAt, b.Status))
        .SingleOrDefaultAsync(cancellationToken);
```

Return the same 404 for absent and other-account bookings to avoid disclosing existence. A database outage must reach error middleware. For cancellation, recheck ownership and the allowed state inside the write transaction. Use a concurrency token or conditional write and verify the affected row count.

| Integration case | Required observation |
| --- | --- |
| Missing, expired or wrong-audience token | 401 and no private data |
| Authenticated caller lacks the action permission | 403 before resource lookup |
| Account A requests B's booking, including with a forged owner query parameter | Same public 404 response shape as a missing ID |
| Owner reads their booking | 200 with only the approved fields |
| Two requests cancel the same booking | One transition and at most one refund or notification |
| B reads after A has populated the cache | No response or cache entry reveals A’s data |

## 5. API contract and reliability

- Define request and response schemas, allowed fields, limits, authorization, errors and examples in OpenAPI. Validate syntax at the boundary, business invariants in Domain and uniqueness and integrity in the database. Explicitly map writable fields. Compute prices, roles and state transitions on the server.
- Return typed resource bodies for 200, 201 with Location for creation and 204 for successful operations without a body. Use [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457.html) for API errors with stable machine codes and an opaque trace ID. Preserve authentication challenge headers. Handle empty or non-JSON gateway failures safely in the client.
- Map malformed input to 400, unauthenticated to 401, denied to 403, missing or deliberately hidden to 404, state conflicts to 409, throttling to 429 with Retry-After where known, and unexpected faults to a generic 500. Never expose stack traces, SQL, tokens, raw rejected values or internal exception messages.
- Set timeouts and cancellation budgets. Retry only transient failures for safe operations with bounded backoff and jitter. For booking and payment writes, persist an idempotency key scoped to actor and operation, compare the request fingerprint and atomically record the outcome. Reuse the original key after a timeout. Reject changed payloads for the same key. Reconcile ambiguous payment outcomes before charging again.
- Use parameterized queries, bounded pagination and projections. Test migrations against representative data. Plan backward-compatible schema changes for older mobile clients. For durable side effects, use a transactional outbox or equivalent and deduplicate deliveries.

## 6. Data ownership and privacy

- Document purpose, sensitivity, access, retention, deletion and recipients for each new data category. Minimize collected data. Use synthetic fixtures. Keep secrets, tokens, precise locations, private messages, raw bodies and full request URLs out of diagnostics.
- Require HTTPS. Trust forwarded headers only from configured proxies. Protect databases, object storage and backups with encryption and scoped credentials. Keep keys separate from data. Test rotation and restoration.
- Disable shared caching of personalized responses by default. For approved private caches, include identity, organization and permission scope in keys. Define invalidation on membership and permission changes and test isolation.
- For uploads, validate actual content, bound size, isolate pending objects, screen before serving, strip sensitive metadata and authorize each download. Never use an uploaded filename as a storage path.
- For every migration, review generated SQL, lock duration, data preservation, indexes and rollback or forward repair. Use expand, backfill and contract phases for incompatible changes. Never edit applied migrations or run production migrations automatically on API startup. Test upgrades from the prior supported schema.

## 7. Pull request and release gates

**Before merge**

- [ ] Describe scope, affected features, decisions, authorization rules, compatibility impact and rollback. Include test commands and their actual outcomes. Explain skipped checks.
- [ ] Restore locked dependencies, verify formatting, build Release and run tests. Enforce project and namespace boundaries with architecture tests. Check secrets, static analysis, licenses and direct and transitive dependency vulnerabilities.
- [ ] Cover invariants in unit tests and use cases with isolated ports. Test HTTP behavior through the ASP.NET Core test host with real policies. Use the production database engine in an isolated environment for query, constraint, transaction and migration tests. Do not substitute EF InMemory for relational tests.
- [ ] Diff generated OpenAPI against the approved baseline. Review route, required field, nullability, enum, status and error changes. Preserve compatibility for supported clients. Require a migration window and retirement plan for breaking changes.
- [ ] Include a failing-before, passing-after regression case for each bug fix. Require independent human review, including a relevant owner for identity, sensitive data, schema and infrastructure changes.

**Before production**

Use the scorecard and retain build, deployment and review evidence. Block unresolved critical or exploitable high-severity findings. Require independent security review before launch and after material identity or payment changes. Exercise revocation, incident response, database restoration and rollback before launch, after material changes and at least quarterly. Identify the on-call owner.

## 8. Adding a feature

Use the [feature template](FEATURE_TEMPLATE.md) to turn the request into acceptance cases, implementation steps and verification evidence.

For an owner-only booking read, follow this sequence. Create only the files the operation needs.

1. Specify the route, authorization matrix, request, success response and errors. Write acceptance cases like those in section 4.
2. Add or reuse Domain rules. For a simple read, a scoped projection may be sufficient.
3. Under Application/Features/Bookings/GetBooking, implement the handler and typed outcome. Resolve the caller from a trusted port. Define the smallest required query interface.
4. Implement the interface in Infrastructure. Add database constraints or migrations only when required.
5. In Api, map the request to the operation and map outcomes to the documented HTTP contract. Register dependencies in startup wiring. Keep authorization policy names centralized.
6. Run the checks in section 7. Update contract fixtures and include reviewer evidence. Do not introduce a second implementation pattern to complete one feature.

## 9. Bootstrap order

1. Agree on the SDK, database engine, identity provider, feature ownership and production support policy. Record decisions.
2. Create the solution and CI gates. Verify each gate with a deliberately failing change in an isolated test branch. Protect the default branch and require human approval.
3. Maintain the authenticated profile read as the reference feature. Demonstrate invalid-token rejection, minimal field exposure and isolation. Document its paths for future contributors.
4. Add further features incrementally, keeping the reference feature and its tests current.

## 10. Required implementation controls

Apply these rules to each feature that uses the capability. The responsible engineer must record the test or review that demonstrates each applicable control.

### C# and .NET

- Check project dependencies in CI, including forbidden references from controllers to concrete infrastructure. Keep domain invariants inside constructors or named operations. Test invalid creation and state transitions. Do not bind request DTOs directly to tracked entities.
- Enable central package version management, commit application lock files and restore in locked mode. Restrict NuGet sources and map internal packages to trusted feeds. Document all analyzer suppressions with scope and justification. Disallow blanket suppression of security, trimming and AOT warnings.
- Keep scoped dependencies out of singletons. Validate service scopes in integration tests. Use one EF Core context per unit of work and never execute concurrent operations on it. Dispose owned resources. Reuse HTTP handlers while keeping authorization headers specific to the current request and session.
- Use explicit JSON contracts and allowlisted polymorphic types. Reject unsupported fields in sensitive writes. Bound input sizes, nesting, collection lengths and decompressed payloads. Avoid runtime type selection from input. Apply timeouts or non-backtracking mode to regexes handling untrusted text.
- Pass time through TimeProvider for expiry and retry logic. Test clock changes, cancellation and timeouts. Once a durable operation commits, use a persisted outcome for reconciliation even when the caller disconnects. Never report cancellation as evidence that a write was undone.
- Avoid logging entire C# records, request objects or exception graphs. Generated string representations can include sensitive properties. Verify log and trace redaction at the actual output destination.

### Accounts, authorization and abuse

- Document a matrix of actor, action, resource, ownership and allowed fields. Cover anonymous, owner, unrelated account, suspended user and privileged roles. Include membership removal, stale credentials, support access and cross-organization access where applicable. Define how quickly revoked privileges must stop working and measure it.
- For account recovery, require short-lived, single-use challenges bound to the account and purpose. Limit attempts and resend costs. Notify the existing trusted channel on credential changes, invalidate affected sessions and test replay and simultaneous redemption. Review the identity provider's recovery and support processes.
- Require recent authentication before linking or unlinking a sign-in provider. Verify control of the new identity. Never merge accounts solely by matching email addresses. Prevent removal of the last viable authentication method without a verified recovery path.
- Require scoped, time-limited administrative access and audit sensitive support actions. Separate production access from development accounts. For high-impact overrides, require independent approval. Prevent privilege changes through profile updates.
- Define per-flow abuse limits, including SMS spending, invitation spam, reservation hoarding and location scraping. Test limits under concurrent requests. Keep an inventory of API versions, hosts, owners, authentication policies and retirement dates. Disable obsolete endpoints and production debug interfaces.

### Key management and personal safety

- Store private keys in managed key stores. Use maintained cryptographic libraries and secure random generators for security-sensitive values. Document key purpose, access, rotation, recovery and revocation. Separate environments and test key replacement.

- For discovery, prevent reconstruction of precise locations from repeated searches. Define visibility defaults, location freshness and minimum precision. Test blocked users across search, cached results, invitations, messaging and notifications. Keep report evidence accessible only to authorized reviewers.
- Define export, deletion and retention behavior for active records, logs, backups, search indexes and vendors. Test deletion followed by backup restoration. Record any required retention and prevent deleted data from reappearing. Review regional and age-related obligations before opening a market.

### Server, integrations and operations

- Separate production, test and development identities, databases, storage and signing permissions. Use least-privilege workload identities and restrict network access to management interfaces. Keep real customer data out of development fixtures.
- Prevent server-side requests to arbitrary destinations. Prefer predefined integration IDs. For necessary URL fetching, constrain schemes, ports and destinations, enforce outbound network restrictions and validate the actual destination on connection and each redirect. Reject unauthorized private, loopback, link-local and metadata destinations.
- Validate external responses as untrusted input. Apply time, size and concurrency limits. Verify webhook signatures using the provider SDK over the required bytes before processing. Enforce freshness per provider protocol, deduplicate event IDs and reconcile out-of-order events against authoritative state. Never mark a payment complete based on a client redirect.
- For browser-based administration with cookies, require secure cookie settings and anti-forgery protection for state changes. Restrict CORS to approved browser origins. Native clients still require full API authorization.
- Define a service owner, availability and latency targets, maximum acceptable data loss and recovery time before launch. Exercise restore in an isolated environment and record actual results. Test provider outages, retry storms and partial deployment. Document which actions fail closed and which remain safely available.
- Protect audit records against modification by application users. Record action, outcome, UTC time, opaque actor and resource references and correlation ID. Restrict access, monitor privileged activity and test alert delivery. Keep audit retention distinct from diagnostic retention.
- Protect branches, require independent review and isolate untrusted PR jobs from credentials. Pin third-party CI actions to reviewed immutable revisions. Generate a software bill of materials (SBOM) and bind build provenance to the artifact digest. Verify signing identity and digest before promotion. Protect recovery access for lost or compromised signing keys.
- Maintain a vulnerability reporting channel and named triage owner. Set response and remediation deadlines by impact and exposure before launch. For suspected active compromise, immediately escalate, contain, preserve evidence and assess notification duties. Track fixes through retest, regression coverage and root-cause review.

## 11. Verification and scoring

Use the [release scorecard](architecture/release-scorecard.md) for each candidate. Its percentages measure reviewed evidence coverage. They cannot establish a probability of safety, compliance or certification.

| Reference | Proposed scope | Required record |
| --- | --- | --- |
| [OWASP ASVS 5.0.0](https://owasp.org/www-project-application-security-verification-standard/) | Server and admin surfaces, target Level 2 with additional Level 3 requirements selected by risk | Record each applicable versioned requirement ID, test and result. Explain exclusions. |
| [OWASP API Security Top 10](https://owasp.org/API-Security/editions/2023/en/0x11-t10/) | Review all ten risk categories across the API inventory | Link abuse scenarios to negative integration tests and mitigations. |
| [NIST SSDF 1.1](https://csrc.nist.gov/pubs/sp/800/218/final) | Development, build protection and vulnerability response | Map practices to owners, CI results, provenance and response records. |

These mappings are targets. Complete the requirement-level register against the pinned references before claiming coverage. Review this standard quarterly and after incidents, major platform changes or new sensitive workflows. Assign a maintainer and record changes and migration dates.
