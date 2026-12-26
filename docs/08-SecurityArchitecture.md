# 08 · Security architecture

The demo uses synthetic accounts and local HTTPS. The browser reaches only the frontend origin. Keep the broker, databases, service endpoints and telemetry viewer on private or loopback interfaces. Terminate browser TLS at the frontend. The internal Compose network and its host are trusted for this single-machine prototype.

| Boundary | Enforcement |
| --- | --- |
| Credentials → Identity | Seed demo credentials at runtime. Use ASP.NET Core Identity password hashing and verification, bounded sign-in attempts and generic errors. Resolve requested business membership on the server. Disable public account creation. |
| Token → API | Issue a 15-minute asymmetric signed access JWT via established .NET token libraries. Include iss, aud, sub, business_id, role, iat, exp and jti. Pin the allowed signing algorithm and validate signature, issuer, audience and lifetime at gateway and service. Restrict private signing key to Identity. Use one logical platform API audience for the demo. [Microsoft JWT bearer guidance](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0) |
| Browser → gateway | Hold bearer token in memory. Sign in again after expiry or reload. Strip identity/tenant override headers, enforce request size limits, permit only expected origins, and rate-limit login and mutations. Logout clears memory and closes hub. Membership changes take effect by token expiry. |
| Service → row | Resolve tenant from validated claim for every query and write. Customer access adds subject equality. Use composite tenant keys, scoped repositories and write-time ownership checks. Treat IDs from paths, filters, command receipts and cursors as untrusted. |
| Browser → SignalR | Authorize connect and close on token expiry. Construct groups from validated tenant, role and subject. Limit query-string bearer extraction to the hub transport path. Redact query strings at every proxy and service. Validate WebSocket Origin against the frontend allowlist. [Microsoft SignalR security guidance](https://learn.microsoft.com/en-us/aspnet/core/signalr/security?view=aspnetcore-10.0) |
| Publisher → broker → consumer | Private vhost, distinct credentials, least-privilege exchange/queue permissions. Only Queue publishes visit changes. Validate event shape before using businessId to create a notice. Restrict parking queue access to the local operator. |

## Data handling and audit

Treat account logins, customer IDs, appointment times and notice content as private. Logs may include traceId, service, action, status and a sanitized error code. Keep tokens, passwords, request bodies, checklist content and query strings out of logs and spans. Queue history records business, visit, actor, transition, version and UTC timestamp for restricted audit. Use parameterized EF queries, explicit command DTOs and escaped plain-text rendering for checklist items.

Inject secrets through local untracked configuration or mounted files with user-restricted access. Keep real data out of demo databases, backups and competition evidence. Access to the host or its volumes is privileged. Multi-host transport security, operational key rotation, emergency token revocation and production data retention require design before onboarding real customers.

If Intelligence is approved, enforce business scope before retrieval, restrict sources to owner-approved preparation material, label generated advice and link its source. Give the model no queue commands. If IoT is approved, authenticate each simulated device, authorize its topic and resolve the business from a server-held binding. Neither optional profile receives tokens that grant operator access.
