# Phase 8 · Running demo review

Microsoft Edge 159 through Playwright against [the existing catalog](http://localhost:5173/catalog), two isolated browser contexts, the native Ocelot Gateway and the existing Windows demo accounts. The owner requested preservation of the current reservation. No booking, transition, tenant setup or service write reached the APIs. Both sessions signed out independently with 204. Error and latency drills used browser interception only.

## Findings

| Priority | Observation and evidence | Suggested fix |
| --- | --- | --- |
| High | The Owner and Customer saw green Live badges. Both messaging probes reported broker_disabled. The oldest pending outbox record exceeded 37 hours. The Customer saw [an empty updates panel](mobile-live-empty-inbox.png). This installation could not deliver messaging events during the test. | For a live demo, verify both processes have AMQP enabled and point at the same isolated RabbitMQ instance. Review pending records before enabling publication. Expose store freshness and delivery health separately from hub connectivity. |
| High | A failed browser refresh left a [green Live status beside a connection error](mobile-board-lost.png). The last count and enabled cancellation control remained on screen. After restoring the GET and retrying, the [board recovered](board-laptop.png). | Label cached values with their last successful read time. Mark stale data clearly and require a successful refresh before enabling actions. |
| Medium | [Device Health Check](mobile-device-choice.png) still offered Choose arrival time despite an open reservation. The action [opened Technical Support](mobile-device-result.png) without explaining the change. The existing reservation remained intact. | Show the active reservation before arrival selection. Use View current visit and explain the one-open-visit rule. |
| Low | [Mobile Repair at 390 px](checklist-mobile.png) wrapped checklist number 04 onto two lines. Edge confirmed two text rectangles and a 20 × 38 px badge. It also wrapped at 768 px. | Keep the number on one line with a nonshrinking first column. Allow wrapping only in the item description. |

## Executed checks

- Owner and Customer sign-in returned 200 in independent profiles. The [Owner catalog](desktop-owner.png) showed three services. Customer controls excluded creation. Signing out as Owner kept the Customer's visit readable.
- [Empty submission](phone-form-validation.png) focused the first invalid field. Duration 241 and 13 preparation lines were rejected. Escape restored focus after a discard prompt. A double click produced one intercepted save during a delay. The saving and cancel buttons were disabled. A browser-supplied 503 showed [actionable feedback and retained input](service-error-390.png). A second deliberate save in a new editor was intercepted too. No successful create or backend duplicate handling was exercised.
- Search produced an empty state and recovered on clear. Duration sorting worked. Keyboard selection opened the [preparation list](tablet-checklist.png). The reserved service's own instructions remained visible on [My visit](tablet-live.png). The cancellation dialog focused Go back. Escape returned focus to Cancel visit without sending a command.
- The operator board showed one reservation, zero waiting and an available counter. Dispatch was disabled. [Walk-in validation](intake-validation-1280.png) rejected a missing and malformed customer ID. A delayed [board refresh](laptop-refresh-pending.png) disabled further refreshes. The [mobile board](mobile-board.png) retained its controls and status.
- The Edge viewport checks included 1440, 1280, 768 and 390 px. The sampled views had no horizontal page overflow or off-screen controls. Normal navigation ran the entrance animation. Emulated reduced motion suppressed it. This used desktop Edge with resized viewports.
- Both SignalR sockets opened. Temporarily blocking negotiation in the Customer context produced the polling label. Visit and notification GETs succeeded 15 seconds apart. After removing the block, negotiation returned 200 and the [connected view](phone-connected.png) returned. No visit-change event was observed. HTTP reads also continued with the hub connected. The earlier isolated Phase 8 broker run is separate evidence.

## Limits

The existing booking was outside the noon UTC arrival window. The current Customer could not book another visit. Check-in, a waiting position, ETA progression, dispatch, completion, resulting notification history and broker-backed changes remain unverified in this session. No clock adjustment, additional customer, broker restart or database edit was used. Retest with an authorized disposable fixture or an eligible arrival and an enabled broker. Browser-level failure injection verifies UI behavior only.
