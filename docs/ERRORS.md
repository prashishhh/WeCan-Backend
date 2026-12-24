# Unhandled errors

Expected outcomes, such as a wrong code or a taken username, are answered by the controllers with their own Problem Details codes. This page covers everything else: exceptions nobody handled. [GlobalExceptionHandler](../src/WeCan.Api/Common/GlobalExceptionHandler.cs) answers them all.

## What the client sees

| Situation | Status | `code` | `Retry-After` |
| --- | --- | --- | --- |
| A temporary dependency failure: lost or refused database connection, too many connections, shutdown, serialization failure, deadlock, lock timeout | 503 | `service_unavailable` | 5 |
| A server-side timeout: statement or command timeout, exhausted connection pool, any cancellation the client did not cause | 503 | `service_unavailable` | 5 |
| The client cancelled or disconnected | 499, no body | none | none |
| Anything else | 500 | `server_error` | none |

Every body holds only `type`, `title`, `status`, `code` and `traceId`. Never a message, stack trace, SQL, driver name or request value.

A 503 does not say whether a write took effect: a connection lost during commit leaves the outcome unknown. The server never retries. A client may retry reads, repeat start and resend with the same `Idempotency-Key`, and treat a 401 after retrying complete as "the account may already exist, sign in".

Business 503 codes keep their meaning and carry no `Retry-After`: `delivery_unavailable` (no email provider, or a phone number while WhatsApp is not configured) and `consent_unavailable` (terms not published).

## Classification

Which failures are temporary is decided next to the dependency, in Infrastructure: [PostgresFailureClassifier](../src/WeCan.Infrastructure/Failures/PostgresFailureClassifier.cs) reads the SQLSTATE or the Npgsql failure type, including through Entity Framework Core wrappers. It never reads messages. The API only sees [IFailureClassifier](../src/WeCan.Application/Failures/IFailureClassifier.cs), so another dependency can add its own classifier without changing the API.

## Logging

Each failure is logged once, by the handler:

- 500 at Error: exception types, stack traces, route template, SQLSTATE if any, trace ID.
- 503 at Warning: exception types, route template, SQLSTATE or failure kind, trace ID.
- Client cancellation at Debug.

Exception messages and exception objects are never logged, because a database or library message can quote personal data. To keep the failure from being logged a second time with its message, the exception handler middleware's own logging is turned off, and Entity Framework Core's command, connection, transaction and save failure events are lowered to Debug. Connection strings already set `Include Error Detail=false` and `Log Parameters=false`.

The trace ID in the response matches the log entry, so a user report can be traced without any personal data.

## Known limit

If a failure happens after the response has started streaming, the middleware cannot send an error response and the exception reaches the server's own log. No endpoint streams today.
