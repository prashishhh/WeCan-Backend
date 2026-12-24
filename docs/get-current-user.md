# GetCurrentUser reference feature

Read this alongside the [backend standard](CODING_STANDARD.md). Follow the working flow below for a new operation. Recheck the actual files and tests after a context reset. The contract and implementation describe what exists. A generated summary is never proof that a feature works.

## Try the feature

Run `bash tools/check.sh` from the repository root. It starts a fresh PostgreSQL cluster, seeds synthetic accounts before the Identity upgrade, uses a separate test writer for storage tests, uses a read-only database role for profile requests and exercises the API with locally signed test tokens. It stops and removes that cluster after testing. No provider account or persistent database is needed.

With an approved host and provider, send `GET /api/v1/users/me` with an Authorization header containing a Bearer access token. With the token server on, a WeCan access token works too and is also checked against its device session on every request, see [ACCOUNT_TOKENS.md](features/login/ACCOUNT_TOKENS.md). There is no request body, user ID or email parameter. The endpoint reads an existing account. It never registers one or issues credentials.

Example 200 response from the synthetic fixture

```json
{
  "id": "00000000-0000-0000-0000-000000000001",
  "displayName": "Alice"
}
```

| Condition | Result |
| --- | --- |
| Missing, invalid or expired access token, or a WeCan token whose device session ended | 401 with Bearer challenge |
| Missing profile:read scope, unusable identity or suspended account | 403 |
| Valid identity without a matching local account | 404 |
| Accessible profile | 200 with only the two fields above and no-store |
| Database failure | Generic 500 with no provider details |

Errors use Problem Details with a stable code and traceId. See the [OpenAPI snapshot](../contracts/openapi.json). Treat the scope and account suspension as independent checks. The identity provider must grant this scope only to delegated user tokens. Confirm the provider’s actual claims before rollout.

## Trace the request

1. [Program](../src/WeCan.Api/Program.cs) registers JWT validation, the scope policy, routing of WeCan tokens by [AccountTokens](../src/WeCan.Api/Features/Login/AccountTokens.cs) to OpenIddict validation with the [session check](../src/WeCan.Infrastructure/Identity/Tokens/RequireLiveSession.cs), dependency lifetimes, Problem Details and OpenAPI. [Policies](../src/WeCan.Api/Common/Policies.cs) centralizes the permission name.
2. [UsersController](../src/WeCan.Api/Features/Users/GetCurrentUser/UsersController.cs) declares the route, named policy and HTTP outcomes. It invokes one handler, passing request cancellation. It explicitly maps successful results to [CurrentUserResponse](../src/WeCan.Api/Features/Users/GetCurrentUser/CurrentUserResponse.cs).
3. [GetCurrentUserHandler](../src/WeCan.Application/Features/Users/GetCurrentUser/GetCurrentUserHandler.cs) asks [ICurrentCaller](../src/WeCan.Application/Features/Users/GetCurrentUser/ICurrentCaller.cs) for verified identity. [HttpCurrentCaller](../src/WeCan.Api/Features/Users/GetCurrentUser/HttpCurrentCaller.cs) reads the authenticated principal and returns either a WeCan account id or an external issuer and subject. It ignores any caller ID supplied in headers or query parameters.
4. [IUserReader](../src/WeCan.Application/Features/Users/GetCurrentUser/IUserReader.cs) finds an external account by issuer and subject, or a WeCan account by id. [PostgresUserReader](../src/WeCan.Infrastructure/Features/Users/GetCurrentUser/PostgresUserReader.cs) binds both values as SQL parameters. [DependencyInjection](../src/WeCan.Infrastructure/DependencyInjection.cs) owns the pooled data source and scoped reader.
5. [User](../src/WeCan.Domain/Features/Users/User.cs) allows only Active accounts with no legacy suspension. The handler returns a [typed result](../src/WeCan.Application/Features/Users/GetCurrentUser/GetCurrentUserResult.cs) without HTTP types. Unexpected failures reach the exception middleware.
6. Check the [domain](../tests/WeCan.Domain.Tests/UserTests.cs), [handler](../tests/WeCan.Application.Tests/GetCurrentUserHandlerTests.cs), [endpoint](../tests/WeCan.Api.IntegrationTests/GetCurrentUserTests.cs), [WeCan token](../tests/WeCan.Api.IntegrationTests/AccountTokenTests.cs), [route policy](../tests/WeCan.Api.IntegrationTests/ApiPolicyTests.cs) and [architecture](../tests/WeCan.ArchitectureTests/LayerTests.cs) tests.

## Build the next operation

For example, a future GetBooking may accept a booking ID. The caller identity must still come from trusted context. Define the new permission, ownership query and allowed response fields before writing code. Do not copy profile:read or assume a supplied booking ID grants access.

- Select one unique operation name. Use it for the controller route name, OpenAPI operationId, application handler prefix and integration test class prefix. For GetBooking these are GetBooking, GetBookingHandler and GetBookingTests.
- Use a registered named policy, inject application operations into the controller and put CancellationToken last. Define typed request fields only when the operation needs them. Keep the feature under Features/Bookings/GetBooking.
- Write SuccessAsync and DeniedAsync in the integration class. Exercise the actual route and assert status, fields and side effects. Cover other owners, missing permissions, stale state, cancellation and applicable concurrency cases. A matching test name cannot prove its assertions are meaningful.
- Run the quality gate. Review the generated contract diff before updating the snapshot. Verify old clients still work. Keep a human reviewer responsible for exceptions and the adequacy of tests.
- Report exact changed paths, actual commands, observed results, assumptions and remaining work. If a referenced type, dependency, route or decision does not exist, report the discrepancy. Do not invent an API or silently weaken a check.
