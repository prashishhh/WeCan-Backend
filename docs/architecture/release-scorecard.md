# WeCan backend release verification

Copy this template per release. The initial state is **unassessed**. Record the candidate version, commit, artifact digests, API version, environment, test date, runtime and database versions, owner, independent reviewer and decision. Store restricted evidence in an access-controlled system. Link sanitized results here.

## Evidence rules

Use the [engineering standard](../../CODING_STANDARD.md) and attach a detailed register. Give each requirement or test its own entry. Record source version and control ID, applicability, platform, expected result, observed result, evidence link, owner, reviewer, date, issue and expiry where relevant.

| ID | Area | Minimum evidence for the review | Initial status |
| --- | --- | --- | --- |
| 01 | Scope | Data flow, threat model, actor matrix, API inventory and pinned control register | Unknown |
| 02 | .NET design | Architecture, invariant, DI scope and analyzer results | Unknown |
| 03 | Identity | Sign-in, callback, token validation, rotation, recovery and linking tests | Unknown |
| 04 | Authorization | Negative function, object, field and organization tests, including revoked access | Unknown |
| 05 | Sessions | Provider refresh replay detection, logout, session revocation latency and privilege changes | Unknown |
| 06 | API boundaries | Invalid input, limits, safe errors and client compatibility results | Unknown |
| 07 | Business integrity | Duplicate writes, concurrency, disconnect and reconciliation results | Unknown |
| 08 | Abuse | Automated flow abuse tests, spending limits and alert delivery | Unknown |
| 09 | Persistence | Schema upgrade, SQL review, constraint, migration recovery and concurrency tests | Unknown |
| 10 | Data isolation | Cache partitioning, private object access and background job authorization tests | Unknown |
| 11 | Network | Origin, redirect, certificate failure and server egress tests | Unknown |
| 12 | Secrets | Key inventory, environment isolation, rotation and recovery exercise | Unknown |
| 13 | Privacy | Permission denial, leakage, retention, export and deletion tests | Unknown |
| 14 | Personal safety | Blocking, reporting, location and notification visibility tests | Unknown |
| 15 | Integrations | External data validation, upload isolation, webhook replay and outage tests | Unknown |
| 16 | Supply chain | Locked restore, scans, SBOM, build provenance, signing and digest verification | Unknown |
| 17 | Operations | Load targets, audit access, restore time, data loss and rollback drill | Unknown |
| 18 | Incident readiness | On-call owner, escalation, revocation, vulnerability triage and retests | Unknown |
| 19 | Independent review | Security review findings, remediation evidence and open exceptions | Unknown |
| 20 | Product quality | Critical API workflows, pagination, time zones, rounding and supported client fixtures | Unknown |

## Decision procedure

1. Use **Pass** only when all applicable checks in the area have current, independently reviewed evidence. Use **Fail** for any failed check, **Unknown** for incomplete or stale evidence, and **N/A** only for a wholly inapplicable area with signed rationale. Fail takes precedence over Unknown. An accepted exception stays visible as a failure. Reuse evidence only when its scope and validity still match the candidate.
2. Calculate coverage as 100 × passed areas / (20 − approved N/A areas). Unknown and failed areas remain in the denominator. Report raw counts too. If scope is unreviewed or the denominator is zero, report **unassessed**. For example, 16 passes, 2 unknowns, 1 failure and 1 approved exclusion give 16/19 or 84.2% and a blocked release.
3. **Block** on any unknown area, missing control register, failed required check without a valid exception, expired exception or missing independent approval. Always block an authorization bypass, exposed credential, untrusted build, unresolved critical vulnerability or exploitable high-severity finding. No percentage overrides these conditions.
4. Record **Approved** only after all applicable checks pass and the release owner signs. Use **Approved with exceptions** only for explicitly approved, time-limited residual risks allowed by the standard. Record the owner, remediation date and rollback trigger. Reassess affected checks after any artifact or configuration change.
