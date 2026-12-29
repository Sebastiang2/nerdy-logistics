# Implementation contracts

## Suggested application shape

Use a small, consistent runtime for all four services. ASP.NET Core is a proposed choice; confirm the team's preferred language before committing to it. Each service should expose health endpoints and emit OpenTelemetry signals. The payment integration may use a provider sandbox or a deterministic test adapter.

| Service | Input | Output | Owned data |
| --- | --- | --- | --- |
| Payment | Verified provider webhook | PaymentCompleted | Payment reference and status |
| Booking | PaymentCompleted | BookingConfirmed or BookingFailed | Booking and customer references |
| Shipment | BookingConfirmed | ShipmentProcessed | Shipment status |
| Tracking | ShipmentProcessed | TrackingStarted | Tracking state and history |

Use a stable booking or journey ID across the workflow. Handle the case where the same payment event arrives more than once. Never charge a real payment method in tests.

## Event example

This is an illustrative contract. Validate it against a versioned schema.

~~~json
{
  "eventId": "evt-001",
  "eventType": "BookingConfirmed",
  "schemaVersion": 1,
  "occurredAt": "2026-01-01T12:00:00Z",
  "correlationId": "journey-001",
  "payload": {
    "bookingId": "booking-001",
    "paymentReference": "payment-001"
  }
}
~~~

Carry W3C trace context in message headers. Use globally unique event IDs in the implementation. Keep private data out of events and telemetry unless required.

## Broker configuration

Use a durable topic exchange such as logistics.events. Bind booking.payment to PaymentCompleted, shipment.booking to BookingConfirmed, and tracking.shipment and payment.shipment to ShipmentProcessed. Bind payment.compensation to BookingFailed when the compensation handler is implemented. Configure retry limits, dead-letter destinations and replay procedures. Test routing and publisher confirms.

## Deployment ownership

Terraform owns cloud resources, network controls, identities, managed databases, registries and monitoring infrastructure. Helm owns application deployments, services, service accounts, probes and autoscaling resources. If Terraform installs cluster add-ons, keep the same add-on out of Helm application charts.

Use separate Terraform roots when platform, data and workload lifecycles require independent applies. Every root has its own backend key. Bootstrap must exist before roots use its backend.

## Minimum acceptance tests

1. Submit a verified test payment and observe one booking, one shipment and a tracking record.
2. Redeliver the same event and verify no duplicate business record.
3. Stop Shipment, build a backlog, restart it and verify eventual completion.
4. Send an invalid event and verify bounded retries and dead-letter handling.
5. Trigger a synthetic alert and follow its runbook.
6. Reject an insecure infrastructure change in CI and verify Finance cannot modify resources.
7. Fail over in an isolated test and verify write authority, replay, measured recovery and failback.

Record observed results and evidence paths. The tests above are planned, not completed.
