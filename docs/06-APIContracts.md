# 06 · HTTP and live contracts

All external paths below are relative to `/api/v1` except the hub and internal probes. JSON uses camelCase, UUIDs and UTC RFC 3339 timestamps. Business context comes from the JWT after login. O = operator or owner, C = customer, A = owner, M = any authenticated member. Customer reads always apply a subject predicate.

| Method and path | Access | Request → success |
| --- | --- | --- |
| POST /auth/token | Anonymous, rate limited | {login,password,businessId} → 200 {accessToken,tokenType,expiresIn,refreshToken}. Login is the email. expiresIn is seconds. |
| POST /auth/register | A, rate limited | {email,password} → 201 Profile. Customer role and owner business are assigned server-side. Duplicate normalized email gives 409 registration_conflict. |
| POST /auth/refresh | Anonymous, refresh credential required | {refreshToken} → 200 fresh token pair. Expiry, revocation and replay give 401 authentication_failed. |
| POST /auth/logout | M | Empty body → 204. Revoke the family named by the validated access JWT. |
| GET /auth/me | M | → 200 Profile for the authenticated subject and business. |
| GET /business | M | → 200 {businessId,displayName} |
| GET /offerings | M | → 200 {items: Offering[]}, ordered by name then offeringId. An empty catalog returns an empty array. |
| POST /offerings | A | {name,durationMinutes,checklist} → 201 Offering with offeringId |
| GET /windows?date=YYYY-MM-DD | M | Business-local date → 200 {zone,items:[{startUtc,endUtc}]} of bookable windows |
| POST /visits/bookings | C | {offeringId,startUtc} → 201 Visit for caller |
| POST /visits/walk-ins | O | {customerId,offeringId} → 201 Visit in Waiting |
| GET /visits/mine | C | → 200 {visit: Visit or null} for own open visit |
| GET /visits/{visitId} | C own, O | → 200 Visit with current estimate where eligible |
| GET /queue | O | → 200 {active,waiting,booked,closedToday,asOfUtc}, active nullable, waiting ordered by sequence and booked by window start; includes overdue unresolved bookings and all future bookings. closedToday contains terminal visits ordered by descending closure time since business-local midnight |
| POST /queue/dispatch | O | Empty object → 200 selected Visit |
| POST /visits/{visitId}/check-in | O | Empty object → 200 Visit |
| POST /visits/{visitId}/complete | O | Empty object → 200 Visit |
| POST /visits/{visitId}/cancel | C own, O | Empty object → 200 Visit |
| POST /visits/{visitId}/no-show | O | Empty object → 200 Visit |
| GET /notifications?cursor=…&limit=20 | C | → 200 {items,nextCursor}, newest received first. Each item has noticeId, visitId, visitVersion, state and occurredAt. Limit 1–100. |

**Identity contract.** Profile has userId, businessId, email and role. Registration requires a valid email of at most 254 characters and a password of 12–128 characters. Unexpected JSON fields (including role or businessId on registration) fail with 400. A denied login returns the same 401 for unknown credentials, lockout and absent membership. Identity commands in the table use their credential/session rules and do not take business command receipts. Refresh is single-use. After a lost refresh response, sign in again. Replaying a used refresh credential revokes its family. Authenticated routes also check current session and membership at Identity. Responses are uncached. The only external Identity routes are the five explicitly listed above.

**Representations.** Offering has offeringId, name (1–80 characters), durationMinutes and checklist (up to 12 plain-text items of 1–160 characters). Visit has visitId, offeringId, customerId, offeringSnapshot (name, durationMinutes, checklist), state, version, reservedStartUtc, reservedEndUtc, checkedInAt, startedAt, endedAt, aheadCount, estimatedWaitMinutes, asOfUtc and tokenNumber. The nullable business-local token is assigned on physical arrival and persists through closure. Inapplicable fields are null. Board entries use Visit. Responses are private and uncached. Cursor binds the last receivedAt and noticeId to the authenticated business and recipient.

**Mutation rules.** Every business mutation requires a client-generated UUID in Idempotency-Key. The Identity endpoints above are exempt. Retrying the same operation, target, actor, key, precondition and body returns the original success status and representation. Reusing the key with changed input returns 409 key_reused. Visit-specific POSTs require If-Match with the quoted decimal visit version. Missing precondition gives 428, stale version 412. Successful single-visit responses include that version as ETag for state changes. Time-dependent estimates can change between reads. New bookings and dispatch use transactional capacity guards.

**Example.** A booking POST with a free start instant returns 201 and state Booked at version 1. At the window start, staff send check-in with If-Match `"1"` and a fresh key. The response is Waiting at version 2. A duplicate network retry with the original key and precondition returns that success. A distinct stale check-in returns 412.

**Errors.** Use application/problem+json with type, title, status, code, traceId and optional field errors. Map malformed input or invalid window alignment to 400, unauthenticated to 401, role denial to 403, invisible or missing resources to 404, and business conflicts to 409 (window_taken, visit_open, counter_busy, queue_empty, illegal_transition, outside_window). Map rate limiting to 429, exhausted lock budget and unavailable dependencies to 503 with Retry-After. Never include SQL, stack traces or tenant details.

**Internal lookup.** Queue uses the caller's bearer token on Business GET /offerings/{offeringId} and Identity GET /customers/{customerId} under /internal/v1. Business returns the scoped Offering. Identity permits O and returns only an existing same-tenant customerId. Neither internal route is exposed by Ocelot. Service probes /health/live and /health/ready are internal.

**Phase 7 live contract.** Authenticated hub at /hubs/v1/flow, with gateway routes for POST negotiation and GET WebSocket upgrades. Notification sends `flowChanged` with an empty object to staff of that business and `visitChanged` with {visitId,version} to the visit customer. A tenant-wide `queueChanged` hint with an empty object tells connected customers to refresh their own estimate. Clients coalesce refreshes, reload on reconnect and poll every 15 seconds while viewing live status. The hub accepts no client-selected groups. Add fields compatibly to v1. Breaking changes require a new version.

## Phase 5 availability and intake

The five implemented Queue routes are GET /windows, POST /visits/bookings, POST /visits/walk-ins, GET /visits/mine and GET /visits/{visitId}. Dates outside the seven-date horizon return an empty list. Booking accepts an explicit UTC timestamp with Z or +00:00. Missing or invalid UUID command key gives 400. An unprovisioned tenant calendar gives 404 calendar_missing. POST and single-visit detail return the quoted integer ETag. Staff can read same-business visits by ID. A different customer or tenant receives 404. Intake returns version 1 and a frozen checklist. Estimates are reserved for the later dispatch milestone.

### Phase 7 transport and recovery

The browser posts to `/hubs/v1/flow/negotiate?negotiateVersion=1` with its bearer header and upgrades via `GET /hubs/v1/flow` on the same origin. Ocelot proxies both. The access token query parameter is valid only for the WebSocket upgrade at that exact path. The server closes the socket on JWT expiry. An unexpected Origin is rejected with 403. Missing or invalid credentials fail authentication. HTTP polling remains the fallback transport for authoritative reads.

`GET /api/v1/notifications` requires active Customer membership and returns private, non-cacheable data. Invalid, foreign or tampered cursors and invalid limits return 400. Fetch a fresh first page on reconnect. The tracker uses Queue state for actions, and shows recent customer history separately. Queue v1 endpoints and their concurrency preconditions are unchanged. Service-local probes are documented in the [runbook](../README.md#phase-7-local-startup).

## Phase 8 HTTP diagnostics

The gateway and APIs send X-Correlation-ID on responses processed by the shared middleware. API failures use application/problem+json with the existing code and a matching traceId. Preserve domain-specific errors, version preconditions and rate limits. Empty authentication and permission failures return generic 401 and 403 problems. An unavailable downstream can return 503 with Retry-After. Refresh stale state before another command. Retain the same idempotency key and payload when retrying an uncertain submission. A local proxy failure before Gateway may lack a trace ID.

Internal host probes are outside /api/v1. Keep them off the public gateway route table.

| Request | Interpretation |
| --- | --- |
| GET /health/live | 200 Healthy while the process serves HTTP. |
| GET /health/ready | 200 Healthy or 503 with a bounded check report. Store connectivity and applied migrations gate store owners. Production Gateway checks its verification key. |
| GET /health/details | JSON status and checks with name, status and reason. Read the body for dependency state. |
| GET /health/broker | Queue and Notification only. Check the separate AMQP connection status. |
| GET /health/outbox | Queue only. oldestPendingSeconds describes the oldest unpublished change, zero when drained or younger than a second. |
