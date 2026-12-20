# Decision log

Decisions made during implementation. Where an entry differs from an earlier document, this log takes precedence.

## Decided

| ID | Date | Decision | Reason |
| --- | --- | --- | --- |
| D-01 | 2026-12-20 | Use the agreed repository layout: infrastructure/, services/, helm/, tests/, runbooks/ and .github/workflows/. Environment roots sit at environments/ENV/CLOUD. This replaces the layout in docs/05, which had an extra platform/ level. | Fewer folder levels. The state keys from docs/05 (azure/platform.tfstate and aws/platform.tfstate) are unchanged, so further roots can be added later. |
| D-02 | 2026-12-20 | Keep one folder each for mysql, rabbitmq and monitoring, with azure/ and aws/ inside. | A single module covering both clouds would make every root configure both providers. |
| D-03 | 2026-12-20 | Build the four services with ASP.NET Core on .NET 10. | Proposed in docs/16 and confirmed by the project owner. |
| D-04 | 2026-12-20 | Pin Terraform to 1.14.x, azurerm to 5.x from 5.16 and aws to 6.x from 6.75. Lock files record the exact provider versions. | Repeatable runs. |
| D-05 | 2026-12-20 | Keep cloud spend as low as possible. See the cost rules below. | Student semester project. |

## Cost rules for the PoC

1. Finish and test everything possible locally before creating cloud resources.
2. Deploy only dev. Staging and prod stay as validated code and are described as a proposal in the report.
3. Create cloud resources for a test session, collect the evidence, then remove them after approval. Do not leave them running between sessions.
4. Use the smallest size that can run the test, with a single node and no zone redundancy in dev.
5. Create budget alerts before the first billable resource. Alerts do not stop spending.
6. Review these before each apply, because they bill while idle: Application Gateway with WAF, VPN gateways, NAT gateways, the EKS control plane, Amazon MQ, RDS and DMS.
7. Run AWS and Azure together only for the replication and failover tests.

Any simplification made in dev for cost must be recorded here and listed as a gap from the production design.

## Open

| ID | Question | Needed before |
| --- | --- | --- |
| O-01 | Exact spending limit and any student credits available | State bootstrap |
| O-02 | Norway East access, permitted VM sizes and quotas on the subscription | State bootstrap |
| O-03 | TrackingStarted has no consumer in docs/04. Proposal: record it in Tracking history without publishing it. | Local event flow |
| O-04 | Booking has a latency target but no API. Proposal: add a small read API. | Local event flow |
| O-05 | Payment recovery targets and tolerance for shipment delay | Recovery testing |
| O-06 | On-premises address ranges. Use a documented example range if none are supplied. | Azure network |
| O-07 | Milestone 1 group blueprint | Report comparison |
