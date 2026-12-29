# 07 · Integration events

Queue and Scheduling publishes one event per committed visit version. Notification is the mandatory consumer. Identity and Business have no integration event in the MVP. The snapshot read at creation avoids a catalog replication pipeline.

| Wire element | v1 contract |
| --- | --- |
| Exchange and binding | Durable topic exchange turnora.events, routing key queue.visit.changed.v1, durable queue notification.visit.v1 bound before publishing |
| Envelope | eventId (UUID), type (VisitChanged), schemaVersion (1), businessId, aggregateId (visitId), aggregateVersion (positive integer), occurredAt (UTC), data. Carry traceparent and optional tracestate as AMQP headers. |
| Payload | customerId, previousState (nullable), state and action. action is one of booked, walkedIn, checkedIn, started, completed, cancelled, markedNoShow. Allowed state pairs follow the [transition table](04-LLD.md). |
| Consumer effects | Insert one immutable notice per event, scoped to businessId and customerId. Use aggregateVersion to order a visit's history. Send live invalidations after commit. |

Example payload on first check-in of a booking:

```json
{
  "eventId": "486f83ce-4b0f-409d-92b1-bf624a95c045",
  "type": "VisitChanged",
  "schemaVersion": 1,
  "businessId": "7f1797d2-3487-47c7-8359-e4f3d80b74b4",
  "aggregateId": "40332215-510b-453f-9574-279e254a21d1",
  "aggregateVersion": 2,
  "occurredAt": "2026-06-15T09:00:00Z",
  "data": {
    "customerId": "f3bfd3d1-4f19-4d13-bc1f-59539078f011",
    "previousState": "Booked",
    "state": "Waiting",
    "action": "checkedIn"
  }
}
```

## Delivery and recovery

1. Write the envelope to Queue's outbox with the visit change. A single publisher reads due rows, publishes persistent messages with mandatory routing, and marks published only after a positive publisher confirm and no unroutable return. Connection loss, return or negative confirm retains the row for backoff and retry. Alert on oldest unpublished age.
2. Notification validates type, version, identifiers and allowed transition. In one local transaction insert its (consumerName,eventId) inbox marker and notice. A duplicate marker is a successful no-op. Acknowledge after commit. A crash after commit and before ack produces a safe duplicate. Publisher confirms and consumer acknowledgements cover different boundaries. [RabbitMQ acknowledgements and confirms](https://www.rabbitmq.com/docs/confirms)
3. Retry transient consumer failures with bounded delayed attempts (1, 5, 30 seconds). Confirm a persistent retry copy with incremented attempt header before acknowledging the original. Preserve eventId. Invalid envelopes and exhausted attempts go to a durable parking queue with a sanitized reason, using the same confirm-before-ack rule. If the retry destination is unavailable, retain the original delivery and pause consumption with backoff.
4. Re-drive parked messages after correcting the cause, preserving the envelope and eventId. Verify one notice per event and reduction in parked depth. Redelivery can reorder versions. Store each distinct notice and display its occurrence time. Live clients fetch current Queue state. A lost SignalR hint heals on poll or reconnect.

Add optional fields within v1 and ignore unknown fields. Introduce a new routing key and separate consumer binding for a breaking schema, with a migration plan to avoid duplicate user notices. Optional IoT observations use a separate namespace and cannot command the queue.

Phase 6 also records checkedIn, started, completed, cancelled and markedNoShow in the local outbox with previous and new states. Replaying a successful command records no additional event.

Phase 5 persists the booked and walkedIn envelopes with trace context in Queue's transaction. Phase 7 activates delivery for those rows as well as new transitions.

## Phase 7 operational binding

The default exchange, key and binding above are configured identically on both hosts. Both declare topology on startup so publishing can continue while Notification is down. BrokerSession uses RabbitMQ.Client 7.2.0, mandatory routing and a confirmation-tracked channel. AMQP messageId and correlationId equal the outbox eventId. The publisher retains it if it must retry after an ambiguous result. Queue dispatch and consumer ordering are independent.

The input, delay and parking queues are quorum queues. The input disables the automatic delivery-count discard limit. The bounded store retry path copies the original bytes with the same ID and a numeric attempt header through `.retry.1`, `.retry.5` and `.retry.30` relative to the input name. Each delay queue uses per-queue TTL and at-least-once dead lettering to the input. Invalid messages or a fourth failed store attempt go to `.parked`. All copies are persistent, mandatory and confirmed before acknowledging the source. A failed redirect closes the session with its original delivery outstanding. Receipt ordering is independent of visit version.

To inspect an incident, check Queue readiness and oldest pending age, both broker probes, input depth, retry depths and parked depth. Restrict access to AMQP payloads. Correct the cause before redrive. Preserve the original eventId and v1 envelope, reset the attempt counter, confirm the new publish before acknowledging the parked copy and reconcile notice counts. Never rewrite a historical visit from a delayed event. Redrive is an operator procedure.

## Phase 8 trace continuity

Queue reuses the stored W3C parent to start a producer span after the original HTTP request has ended. The publisher adds its ASCII traceparent to the AMQP headers. Notification creates a consumer span and passes the new context on retry or parking. A missing or invalid parent permits a fresh trace. Treat all trace context as diagnostic input only. The JSON payload, visit version, event ID, transaction boundaries and confirmation rules stay at v1. The current implementation propagates traceparent only.
