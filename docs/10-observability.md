# Observability

## Signals

- Metrics detect degradation and track service-level objectives.
- Structured logs explain actions and errors.
- Distributed traces connect requests and asynchronous events.

Instrument services with OpenTelemetry. Run collectors in each cloud. Export Azure telemetry to Azure Monitor and Application Insights, and AWS telemetry to CloudWatch and X-Ray. Use Grafana for shared dashboards where data sources and access allow. Monitor cloud resources with native diagnostics as well.

Propagate trace context in HTTP and RabbitMQ message headers. Link producer and consumer spans and include a business correlation ID and event ID. Test a trace across Payment, Booking, Shipment and Tracking.

## SLOs and alerts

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
