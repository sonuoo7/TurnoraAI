# 08 · Security architecture

The demo uses synthetic accounts and local HTTPS. The browser reaches only the frontend origin. Keep the broker, databases, service endpoints and telemetry viewer on private or loopback interfaces. Terminate browser TLS at the frontend. The internal Compose network and its host are trusted for this single-machine prototype.

| Boundary | Enforcement |
| --- | --- |
| Credentials → Identity | Seed demo credentials at runtime. Use ASP.NET Core Identity password hashing and verification, bounded sign-in attempts and generic errors. Resolve requested business membership on the server. Disable public account creation. |
| Token → API | Issue a 15-minute asymmetric signed access JWT via established .NET token libraries. Include iss, aud, sub, business_id, role, iat, exp and jti. Pin the allowed signing algorithm and validate signature, issuer, audience and lifetime at gateway and service. Restrict private signing key to Identity. Use one logical platform API audience for the demo. [Microsoft JWT bearer guidance](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-9.0) |
| Browser → gateway | Hold bearer token in memory. Keep the rotating refresh token in memory as well. Refresh once before access expiry and sign in after a reload or lost refresh response. Strip identity/tenant override headers, enforce request size limits, permit only expected origins, and rate-limit login and mutations. Logout revokes the current session family in Identity. Clients clear both credentials. Identity checks live membership and family on protected requests. |
| Service → row | Resolve tenant from validated claim for every query and write. Customer access adds subject equality. Use composite tenant keys, scoped repositories and write-time ownership checks. Treat IDs from paths, filters, command receipts and cursors as untrusted. |
| Browser → SignalR | Authorize connect and close on token expiry. Construct groups from validated tenant, role and subject. Limit query-string bearer extraction to the hub transport path. Redact query strings at every proxy and service. Validate WebSocket Origin against the frontend allowlist. [Microsoft SignalR security guidance](https://learn.microsoft.com/en-us/aspnet/core/signalr/security?view=aspnetcore-9.0) |
| Publisher → broker → consumer | Private vhost, distinct credentials, least-privilege exchange/queue permissions. Only Queue publishes visit changes. Validate event shape before using businessId to create a notice. Restrict parking queue access to the local operator. |

## Identity controls in Phase 3

The authenticated owner registers customers in their own business. The registration DTO accepts only email and password. Staff provisioning is a trusted host operation. ASP.NET Core PasswordHasher salts and hashes passwords. The service checks a dummy hash for unknown accounts. Five wrong passwords for an existing membership lock password login for 15 minutes. Lock state belongs to the account. Existing sessions remain independently revocable. Identity limits login and refresh to a combined 30 requests per minute per connecting IP, and registration to 10 per minute per authenticated owner. Behind the local gateway, the IP limit is shared. Limits reset on process restart.

RS256 signing uses an Identity-only private PEM. Both validators use the public PEM and pin issuer, audience, signature algorithm and lifetime with zero clock skew. The JWT includes a session ID (sid). Defaults are 15 minutes for access and seven days absolute for the refresh family. Configure Jwt:AccessMinutes (1–60) and Jwt:RefreshDays (1–30) at Identity. Configure Jwt:Issuer and Jwt:Audience consistently at both hosts. A missing verification key fails closed.

Identity creates a random 256-bit opaque refresh credential, persists its digest, and rotates it transactionally. Reuse of a consumed credential revokes every descendant in that family. Logout also revokes the family. Other sessions remain independent. Gateway validation is stateless. Identity checks active family, subject, business and role against its own store, including on requests forwarded by the gateway. A future service that only validates the JWT can accept it until expiry. [Refresh rotation guidance](https://www.rfc-editor.org/rfc/rfc9700.html#section-4.14.2)

The security journal records staff provisioning, customer registration, login success/failure, lockout, rotation, replay and logout. Request bodies and authorization headers are excluded from application logs. Development HTTP is for synthetic loopback traffic. Use HTTPS before carrying real credentials.

## Data handling and audit

Business independently validates the access JWT and checks the same bearer credential against Identity's live profile endpoint with a two-second timeout before reading or mutating the catalog. Tenant and actor come from the signed claims. A logged-out family receives 401. Failure to reach Identity returns 503 before a Business write. The browser sends same-origin requests through the Vite development proxy to Ocelot. Its in-memory session serializes refresh calls and discards both credentials on logout or failed rotation. The UI displays the create form only for Owner; the owner policy is enforced at the gateway and at Business.

Treat account logins, customer IDs, appointment times and notice content as private. Logs may include traceId, service, action, status and a sanitized error code. Keep tokens, passwords, request bodies, checklist content and query strings out of logs and spans. Queue history records business, visit, actor, transition, version and UTC timestamp for restricted audit. Use parameterized EF queries, explicit command DTOs and escaped plain-text rendering for checklist items.

Inject secrets through local untracked configuration or mounted files with user-restricted access. Keep real data out of demo databases, backups and competition evidence. Access to the host or its volumes is privileged. Multi-host transport security, operational key rotation, emergency token revocation and production data retention require design before onboarding real customers.

If Intelligence is approved, enforce business scope before retrieval, restrict sources to owner-approved preparation material, label generated advice and link its source. Give the model no queue commands. If IoT is approved, authenticate each simulated device, authorize its topic and resolve the business from a server-held binding. Neither optional profile receives tokens that grant operator access.

## Phase 7 connection boundary

The allowed origin is an exact, configured value at Gateway and Notification. Ocelot checks authentication before negotiation and upgrade. Notification validates the same credentials independently, checks the active session with Identity for negotiation, connection and inbox reads, and closes sockets at bearer expiry. Reconnect rebuilds membership from the verified business_id, role and sub claims. Only the customer group scoped to both business and subject receives a visit identifier. Operator and tenant-wide estimate groups receive empty hints. The hub exposes no group-selection RPC.

The client clears its in-memory session on sign-out and stops the hub on unmount. Remote revocation is checked on new connections and HTTP reads. An already open, independently revoked socket can receive hints until access expiry. Treat WebSocket URLs and negotiation responses as sensitive. Disable query logging in every hosting layer, including reverse proxies and diagnostic captures. Use TLS outside the synthetic loopback demo.

Restrict AMQP to a private virtual host. The local single-machine fixture uses a trusted account for both processes. Separate service accounts should allow the exact topology declarations, bindings, confirms and retry destinations. Only Queue needs write access to the visit exchange. Do not permit untrusted publishers or expose parked bodies to the browser.

## Phase 8 diagnostic boundary

Keep the local viewer, Prometheus endpoint, health routes and broker UI private. Span tags use bounded dimensions. Exclude URLs, search parameters, SignalR tokens, SQL, message bodies, tenant and customer identifiers. Serilog writes fixed application templates with action, status, timings, outcome, service and trace context. Request bodies, arbitrary exception text and framework URL logs are excluded. Keep nginx access logs off for the WebSocket proxy. Correlation IDs help locate failures and grant no access.

Keep the ignored demo directory private to the current user. The Compose helper generates a distinct fixture with file-mounted JWT keys and local environment variables. Only Identity mounts the signing key. Local administrators can read Compose environment values and mounted files. Avoid recording rendered configuration, process environments or credentials. Host ports bind to loopback. The Compose browser connection uses TLS at the reverse proxy. Its private network uses HTTP, AMQP and OTLP. The Windows development profile uses HTTP on loopback. Keep both profiles on a trusted demo computer.
