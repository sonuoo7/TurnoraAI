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

Phase 5 persists the booked and walkedIn envelopes with trace context in Queue's transaction. Delivery and consumer processing remain on the days 17–20 roadmap.
