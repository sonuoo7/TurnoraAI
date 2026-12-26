# 01 · Problem statement

At an independent repair counter, a customer can spend half an hour in the shop before learning that intake requires the device charger. Meanwhile, the operator answers repeated questions about the queue and decides from memory who arrived first. A salon faces a similar coordination problem when clients arrive for consultations. These are working hypotheses to validate with an operator.

| Actor | Decision they need to make | Information Turnora should provide |
| --- | --- | --- |
| Customer | Can I prepare and time my visit? | Service checklist, available arrival windows, own visit status and estimated wait |
| Counter operator | Who is eligible to serve next? | Checked-in list, stable order, current customer and allowed actions |
| Owner | Can my team run the counter consistently? | Tenant-specific offerings, expected duration and a reproducible visit history |

## Proposed outcome

A customer reads the checklist and books an intake window. A walk-in can join at the counter. Staff confirm physical arrival for both. Each customer sees their own progress while the operator works one visit at a time. Completion records the end of counter service. A multi-day repair job is outside this visit lifecycle.

## Measuring value

For a pilot, compare equivalent opening periods before and after adoption. Record median and 90th-percentile on-site wait (check-in to start), fraction arriving with all requested items (manual tally), and status enquiries per ten visits (manual tally). Record sample sizes and staffing levels. Report missing or abandoned visits separately. No field baseline or impact claim exists yet.

The competition demo can establish deterministic order, checklist availability, live updates and failure recovery using scripted visits. Real-world wait reduction requires operator observations beyond that demo.
