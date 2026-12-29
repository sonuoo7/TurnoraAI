# 05 · Database design

Each service owns a separate EF Core migration history and SQLite volume. An identifier from another service is an opaque value. No cross-database joins, foreign keys or transactions. Use UTC integer epoch milliseconds for instants, UUID strings for public IDs, integers for versions, explicit length and range checks, and foreign key enforcement on every connection.

```mermaid
erDiagram
  USERS ||--o{ USER_ROLES : holds
  ROLES ||--o{ USER_ROLES : assigns
  USER_ROLES ||--o{ REFRESH_TOKENS : scopes
  BUSINESS ||--o{ OFFERING : lists
  COUNTER ||--o{ VISIT : handles
  VISIT ||--|{ VISIT_HISTORY : records
  VISIT ||--|{ OUTBOX : emits
  INBOX ||--|| NOTICE : deduplicates
  USERS {
    string userId PK
    string login UK
    string passwordHash
  }
  USER_ROLES {
    string businessId PK
    string userId PK
    string role
  }
  VISIT {
    string businessId PK
    string visitId PK
    string customerId
    string state
    int version
    int checkInSequence
  }
  NOTICE {
    string noticeId PK
    string businessId
    string recipientId
    string sourceEventId UK
  }
```

| Database | Tables, key fields and invariants |
| --- | --- |
| Identity | Users has a unique normalized email, framework password hash, failure count and optional lockout expiry. UserRoles is the membership keyed by (BusinessId, UserId) with foreign keys to Users and Roles. The Roles table constrains names to Owner, Operator and Customer. |
| Business | Business keyed by businessId with display name. Offering keyed by (businessId, offeringId), references Business, stores name, expected minutes (1–240), ordered checklist JSON. Owner create command receipts live here. |
| Queue | Counter keyed by businessId with zone, opening and closing local times and next sequence. Visit keyed by (businessId, visitId) references Counter. Holds customerId, offeringId, snapshot JSON, optional reserved start/end UTC, state, version, optional sequence, created/check-in/start/end times. Version starts at 1. |
| Queue journal | VisitHistory keyed by (businessId, visitId, version) with transition, actorId and occurredAt. Outbox keyed by eventId with tenant-qualified visit reference, version, event body, trace context, attempts, nextAttemptAt and publishedAt. Unique (businessId, visitId, version). |
| Business and Queue | Each has CommandReceipt keyed by (businessId, actorId, operation, idempotencyKey), with normalized request fingerprint, status, response body, ETag if applicable and createdAt. Retain for the demo lifetime. |
| Notification | Inbox primary key (consumerName, eventId), receivedAt. Notice keyed by noticeId, stores businessId, recipientId, visitId, visitVersion, state, occurredAt, receivedAt and unique sourceEventId. Notice and inbox marker persist together. |
| Optional services | Intelligence owns tenant-qualified documents and chunks with source references. IoT owns tenant-qualified device bindings and unique device observation IDs. Define migrations only if the stretch scope is approved. |

## Identity migration

InitialIdentity creates Users, Roles, UserRoles, RefreshTokens, LoginAttempts and SecurityAudits in the service-owned SQLite file. Roles are migration data. Bootstrap staff credentials come from runtime configuration. Each refresh row has a 64-character SHA-256 digest primary key, indexed family UUID, membership foreign key, absolute expiry, consumption time and revocation time. All descendants inherit the original family expiry. Retain consumed rows during the family lifetime for replay detection.

LoginAttempts stores optional known user ID, attempted business ID, time and outcome, indexed by user and time. SecurityAudits stores action, optional actor and subject IDs, business and UTC epoch milliseconds, indexed by business and time. Failed logins and replay revocations commit before returning 401. A SQLite immediate transaction serializes registration, login counters, rotation and family revocation. Login attempts and audit entries remain private to Identity. This phase has no integration event.

## Business migration

The Phase 4 InitialBusiness migration creates Businesses, Offerings and CommandReceipts. Both dependent tables reference their own tenant profile. Offering validation trims plain text, preserves checklist order, and enforces the documented length, count and duration bounds. Each successful create and its receipt commit together under one SQLite write transaction. Receipts store the normalized payload fingerprint, original status and response, and UTC creation time. Retention covers the demo lifetime. Tenant profiles come from trusted configuration keyed by the same UUID as Identity membership.

## Phase 6 migration

VisitServiceTimes adds nullable UTC epoch-millisecond StartedAt and EndedAt to Visits. Existing Phase 5 rows retain their IDs, reservations, receipts and check-in sequences. The visible token is the existing business-local check-in sequence. Completion, cancellation and no-show set EndedAt. All state changes persist the new version, history, pending envelope and command receipt in the same transaction.

## Critical Queue indexes

- Unique (businessId, customerId) for states Booked, Waiting and InService enforces one open visit.
- Unique (businessId, reservedStartUtc) for reserved visits with state other than Cancelled. Cancelling after check-in can free only a past window, which cannot be rebooked.
- Unique businessId where state is InService enforces one active counter occupant.
- Unique (businessId, checkInSequence) where sequence exists. Index (businessId, state, checkInSequence) for dispatch and position.
- Index pending outbox by (nextAttemptAt, eventId) where publishedAt is null. Index notices by (businessId, recipientId, receivedAt, noticeId) for stable pagination.

Enable WAL on local disk, keep write transactions short and use the SQLite online backup facility for a consistent per-service snapshot. For a coordinated demo checkpoint, quiesce writes and drain messaging first. Exercise migrations on a copy of the previous schema and restore into fresh volumes. Retain synthetic history, receipts and inbox markers through the demo. A production retention policy requires separate review. [SQLite WAL documentation](https://www.sqlite.org/wal.html)

## Phase 5 implementation

InitialQueue creates Counters, Visits, Receipts, VisitHistory and Outbox, including the filtered capacity, open-customer, sequence and pending-event indexes above. Open/close are local HH:mm values. Instants are UTC epoch milliseconds. An immediate SQLite transaction allocates a walk-in sequence and records all four intake effects. The provider uses a one-second busy timeout. Queue startup migrates its own store and accepts tenant calendar seeds only from trusted configuration.

## Phase 7 persistence

Queue reuses the existing Outbox columns, primary key and pending-row index. A new row is immediately due (nextAttemptAt = 0). Previously persisted timestamps remain valid. The next due time doubles as an expiring publisher lease. Publishing changes attempts, nextAttemptAt and publishedAt only. No second queue or Queue migration is required.

Notification applies InitialNotices to its own SQLite database on startup. Inbox has primary key (consumer,eventId). Notices uses the source UUID in canonical form as noticeId. The index (businessId,customerId,receivedAt,noticeId) supports protected cursor pagination. Time columns store UTC Unix milliseconds. New event versions append immutable rows, including late arrivals. Receipt order is distinct from visit version order. The API returns occurredAt to the client and never exposes the recipient keys. A restore must keep both Notification tables together.

```mermaid
erDiagram
    Inbox ||--|| Notices : "same source UUID and transaction"
    Inbox {
        string consumer PK
        uuid eventId PK
        long receivedAt
    }
    Notices {
        string noticeId PK
        uuid businessId
        uuid customerId
        uuid visitId
        int visitVersion
        string state
        long occurredAt
        long receivedAt
    }
```

The relationship is logical. Each service migrates and queries its own SQLite file. Preserve the local Data Protection key ring to keep existing customer cursors readable. If a cursor becomes invalid, fetch the first page again.

## Phase 8 store diagnostics

No schema or ownership change. The existing Queue outbox trace parent travels with the corresponding visit change. The oldest unpublished age uses the matching business, visit and version in local history and a UTC timestamp. Notification deduplication remains local. Readiness checks never apply migrations. Start each service normally to run its migrations before accepting requests. Compose mounts a separate /data volume for each SQLite service, including SQLite journal files.
