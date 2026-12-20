# Migration strategy

## Approach

Refactor Booking, Shipment and Tracking incrementally using Strangler Fig. Keep Warehouse and ERP on-premises for at least two years. Use a façade to route eligible requests and an anti-corruption layer to translate legacy interfaces and events.

| Wave | Workload | Reason |
| --- | --- | --- |
| 0 | Platform | Establish networking, identity, delivery and observability |
| 1 | Tracking | Candidate for extraction using legacy shipment updates |
| 2 | Shipment | Can consume legacy booking events through the adapter |
| 3 | Booking | Revenue-critical, requires careful cutover |
| 4 | Warehouse and ERP | Retain on-premises; reassess after the required period |

Validate dependencies before committing to this order. Payment is a proposed integration boundary and its migration scope needs confirmation.

## Data migration

1. Inventory tables, owners, dependencies, retention and data quality.
2. Load the relevant historical data into the new service database.
3. Capture ongoing source changes using a supported CDC method.
4. Monitor lag and compare counts, key fields and business totals.
5. Run shadow reads or isolated comparisons without duplicate side effects.
6. Freeze conflicting writes for the cutover scope, drain changes and validate.
7. Transfer write ownership to the new service and route the selected cohort.
8. Observe error rate, latency, event processing and customer outcomes.

Only one system owns writes for a given record or cohort. Legacy integrations that still need updates receive controlled events or API updates. Define reconciliation for each dependency.

## Cutover and rollback

Use low-traffic windows and rehearsals. Proposed rollout cohorts are 5%, 25%, 50% and 100%, subject to validation. Keep each booking's ownership stable across the workflow.

Stop on critical data mismatches, unreconciled transactions, failed business checks or a breached migration window. Set lag and performance thresholds before cutover. If rollback is needed, stop new writes, reconcile new transactions into the legacy system, then restore legacy write ownership and routing. Do not simply redirect traffic after new writes.

Trade-off: parallel operation increases cost and complexity. The residual risk is incomplete reconciliation across legacy and cloud systems.
