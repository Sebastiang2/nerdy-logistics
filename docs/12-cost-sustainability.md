# Cost governance and sustainability

## FinOps

Tag resources with workload, environment, owner and cost centre. Use Azure Cost Management and AWS Cost Explorer. Show actual PoC spend separately from production estimates. Capture billing periods, currencies and assumptions.

Allocate shared cluster, broker, network and monitoring costs using a documented driver such as measured usage. If usage is unavailable, disclose the allocation method. Showback reports cost to owners; chargeback requires an agreed internal billing model.

| Cadence | Owner | Action |
| --- | --- | --- |
| Daily | Platform team | Investigate budget alerts and unusual spend |
| Weekly | Service owners | Review utilisation, scaling and egress |
| Monthly | Finance and platform leads | Review workload showback, forecasts and optimisation |
| Quarterly | Management | Reassess resilience targets and investment |

Propose budget alerts at 80% and 100%. Alerts do not automatically stop spending. Track cross-cloud CDC, telemetry and backup transfer separately. Keep services near their data. Require review for new high-volume inter-cloud paths.

## Sustainability

Right-size nodes and databases from measured utilisation. Scale dev environments down when unused. Apply retention and archival policies to logs, backups and old events. Avoid unnecessary cross-cloud copies.

Track resource-hours per successful booking, idle capacity and data transferred per workload. Establish a baseline before setting numerical reduction targets. Verify changes against availability, latency and recovery SLOs. Standby capacity has an ongoing footprint and cost, so retain enough to meet tested recovery objectives.

## Evidence

Capture actual cost reports, an allocation example and before/after resource utilisation from a controlled optimisation. Mark estimates and unimplemented proposals clearly.
