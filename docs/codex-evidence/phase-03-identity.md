# Phase 3 · Identity

Phase 3 continued from the four partial Domain, Application and bearer-security files on SDK 9.0.321. The owner authorized Identity and gateway integration. The existing Phase 2 index and unrelated root package-lock.json were left alone. The original 16 Phase 2 tests passed before implementation and ran again in the final suite.

## Change inventory

| Location | Delivered |
| --- | --- |
| Identity.Domain and Identity.Application | Account lockout rules, membership and journal entities, explicit ports, owner registration, trusted staff bootstrap, session issuance, rotation and logout use cases. |
| Identity.Infrastructure | EF Core SQLite model, initial migration/designer/snapshot, scoped store, immediate write transactions, ASP.NET Core password hasher and RSA JWT issuer. |
| Identity.Api | Versioned login, registration, refresh, logout and profile endpoints, internal scoped customer lookup, request validation, rate limits, ProblemDetails, bearer OpenAPI metadata, migrations on startup and store/key readiness. |
| BuildingBlocks/Turnora.Security and Observability | Shared bearer validation and authorization policies, HTTP error responses, development Identity CORS and reduced diagnostic logging. |
| Gateway and Turnora.slnx | Ocelot Identity routes in ocelot.json and solution reference to the security project. The existing development probe routes remain gated by environment. |
| tests/Turnora.Services.Tests and tests/Turnora.Gateway.Tests | Unit rules, isolated SQLite-backed integration fixtures, HTTP security flows, concurrency and gateway boundary tests. |
| README.md, AGENTS.md and design docs | Local key setup, bootstrap, contracts, physical database design, security and architecture decisions, test evidence and phase review boundary. |

## Verification

| Command or exercise | Actual result |
| --- | --- |
| dotnet --version | 9.0.321 |
| dotnet restore Turnora.slnx --source https://api.nuget.org/v3/index.json -m:1 | Restored the solution successfully, including .NET 9 JWT bearer and EF design packages. |
| dotnet-ef migrations add InitialIdentity --no-build --project src/Services/Identity/Turnora.Identity.Infrastructure | EF CLI 9.0.23 generated the migration and snapshot. Integration and native startup applied it to fresh SQLite files. |
| dotnet build Turnora.slnx --no-restore -m:1 --disable-build-servers -v:q | Succeeded with zero warnings and zero errors. |
| dotnet test Turnora.slnx --no-build -m:1 --verbosity quiet | 32 passed, zero failed, zero skipped. Gateway assembly 8, services assembly 24. VSTest retained its Phase 2 informational message about the temporary artifact directory. |
| Native Identity and Ocelot on ports 5001 and 5000 | Readiness succeeded. Direct development OpenAPI declared the bearer scheme and marked the protected profile operation. Through the gateway, anonymous profile gave 401; owner login, customer registration, customer login and profile gave 200/201. Customer registration by a customer gave 403. |
| Native session and persistence exercise | Refresh succeeded once. Replay gave 401 and the descendant access token could no longer read the profile. Owner logout gave 204 and a subsequent profile read gave 401. After restarting Identity on the same SQLite file with bootstrap removed, the customer could still log in. Both hosts stopped and temporary synthetic data and keys were removed. |

The automated suite covers password hashing, lock expiry, duplicate registration, rejected role/tenant fields, tenant-scoped operator lookup, login for the wrong business, lockout and generic failures, wrong signature/issuer/audience, expired access and refresh credentials, per-owner registration throttling, login throttling, rotation races, replay isolation, logout and protected gateway routes.

## Operational limits

The demo uses single-host SQLite and in-process rate limiters. Proxied credential requests share the gateway's connecting IP at Identity. The profile and registration paths check live session state at Identity. The gateway validates signed tokens locally and forwards them to Identity for that live check. Future resource services need an explicit revocation policy. Provisioning additional tenants and staff is a trusted configuration operation. The application stores security events locally; export, production retention and operational signing-key rotation are deferred. All exercised requests used synthetic accounts and local HTTP. Production TLS and deployment were outside this phase.

The [API contracts](../06-APIContracts.md), [security architecture](../08-SecurityArchitecture.md) and [local startup instructions](../../README.md) describe the supported configuration. Phase 4 awaits owner review.
