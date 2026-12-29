# Data and messaging

## Database layout

Create payment, booking, shipment and tracking databases on Azure MySQL Flexible Server and RDS MySQL. Each service gets a dedicated least-privilege database user. The PoC can share a server per cloud. Use private networking, TLS, backups and point-in-time recovery where supported. Verify restore procedures.

Schemas are owned by each service. Include an outbox table for events and an inbox or processed-message table for consumers. Use unique event IDs and business identifiers. Apply backward-compatible expand/contract schema changes before removing old columns.

## RabbitMQ topology

Use a durable exchange for integration events and a durable queue per consumer. Example routing keys

| Event | Publisher | Consumer |
| --- | --- | --- |
| PaymentCompleted | Payment | Booking |
| BookingConfirmed | Booking | Shipment |
| ShipmentProcessed | Shipment | Tracking, and Payment to measure the wait (D-40) |
| BookingFailed | Booking | Payment compensation handler |

Define versioned event envelopes containing event ID, event type, schema version, occurred-at UTC, correlation ID, trace context and the minimum required payload. Validate contracts in CI.

Use publisher confirms, durable queues, appropriate persistent messages and manual consumer acknowledgement after the business transaction commits. Verify routing and handle unroutable messages. Use bounded retries, dead-letter handling and alerts. Test duplicate delivery and out-of-order events.

## Reliable publication

1. Write business changes and an outbox event in the same local database transaction.
2. A relay publishes the outbox event and waits for broker confirmation.
3. Mark the event published. A crash can cause another publication.
4. Consumers deduplicate using event ID, committing the inbox record and business update together.
5. Retain event history and processing records for the recovery window.

For payment or other external side effects, use provider idempotency keys and reconcile provider records. Database deduplication alone cannot guarantee exactly-once external effects.

## Cross-cloud recovery

RabbitMQ clusters provide local availability. They do not automatically mirror business messages to the other cloud. The proposed recovery path uses replicated retained outbox and inbox records to reconstruct pending work in AWS. Replay can duplicate events. Consumers must be idempotent.

Replicate data with a validated CDC configuration. AWS DMS is a candidate for Azure MySQL to RDS MySQL. Check engine versions, binlog retention, schema limitations, connectivity and validation results. Test event replay and the recovery of in-flight transactions. Retain outbox data until the required recovery window and replication checkpoints are satisfied.

## Trade-offs

A shared database server reduces cost and shares failure scope. RabbitMQ portability adds Azure-side operations. Replication lag can lose recent writes during a sudden outage. Measure the actual recovery point.
