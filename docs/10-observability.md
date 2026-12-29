# Observability

## Signals

- Metrics detect degradation and track service-level objectives.
- Structured logs explain actions and errors.
- Distributed traces connect requests and asynchronous events.

Instrument services with OpenTelemetry. Run collectors in each cloud. Export Azure telemetry to Azure Monitor and Application Insights, and AWS telemetry to CloudWatch and X-Ray. Use Grafana for shared dashboards where data sources and access allow. Monitor cloud resources with native diagnostics as well.

Propagate trace context in HTTP and RabbitMQ message headers. Link producer and consumer spans and include a business correlation ID and event ID. Test a trace across Payment, Booking, Shipment and Tracking.

## Measurements

The services report these, and leave out the health checks. Prometheus writes the names with underscores and adds the unit, such as `nerdy_parcel_wait_seconds`.

| Measurement | Reported by | Used for |
| --- | --- | --- |
| http.server.request.duration | Every service, per route and status | Availability and latency of requests that were answered |
| http.client.request.duration | The customer page, per service called | The same, seen by the caller. Also counts calls to a service that is down. Select on server_address, because sending the metrics is counted here too |
| nerdy.parcel.wait | Payment | The Shipment SLO: time from payment to consignment number, for finished parcels |
| nerdy.parcel.oldest_wait | Payment | The oldest paid parcel that still has no number. 0 when none is waiting |

## SLOs and alerts

The decided targets, error budgets and burn-rate alerts are in docs/17 (D-35 and D-38). They take precedence over the proposals below.

| Signal | Proposed target or action |
| --- | --- |
| Booking and Tracking availability | 99.9% external objective, 99.95% internal target |
| Booking and Tracking API latency | P95 below 200 ms at agreed load |
| Shipment completion | Monitor processing delay and backlog age against an agreed target |
| Broker | Queue depth, oldest message age, dead letters, publish failures |
| Database | Connections, query latency, replication lag and backup failures |
| Kubernetes | Ready pods, restarts, CPU, memory and scaling limits |
| Payment | Failures and confirmation delay |

Define availability from valid user requests and successful outcomes over the agreed measurement window. Synthetic checks complement real request metrics. Define error-budget burn alerts with short and long windows and link each actionable alert to a runbook. Tune thresholds against real traffic and avoid paging on every transient issue.

## Logging and security

Collect relevant Azure Activity Logs, AWS CloudTrail and GuardDuty findings, Kubernetes audit logs, GitHub audit events and on-premises security logs in Microsoft Sentinel. Keep critical source logs and native alerts independently accessible during Azure outages.

Use structured logs with time, service, operation, trace ID, correlation ID and outcome. Remove secrets, payment card data and unnecessary personal information. Define access controls, retention and ingestion budgets. Do not make business processing depend on telemetry availability.

## Trade-offs

Telemetry improves detection and investigation but increases cost. Sample traces appropriately and retain security evidence according to approved policy. Sentinel creates an additional Azure dependency.
