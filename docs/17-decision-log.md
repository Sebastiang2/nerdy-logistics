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
| D-06 | 2026-12-20 | Record TrackingStarted in Tracking history without publishing it, and give Booking a small read API. The code for both is drafted but paused. | TrackingStarted has no consumer in docs/04. Booking has a latency target but no API to measure. |
| D-07 | 2026-12-20 | Use only managed databases: Azure MySQL Flexible Server, and RDS MySQL on AWS. No MySQL container for local development. | Project owner's decision. Database tests therefore need the cloud dev environment. |
| D-08 | 2026-12-20 | Protect the state storage with an IP allow list and Entra ID instead of a private endpoint. | Avoids the cost of an endpoint and a private runner. Gap from docs/05: production should use private access. |
| D-09 | 2026-12-20 | Budget alert of 350 NOK a month for the whole subscription, at 50, 80 and 100%. | The owner's limit is 400 NOK. The subscription has no spending limit of its own. |
| D-10 | 2026-12-20 | Build in small steps, Azure before AWS. | Each step can be reviewed, tested and removed. |
| D-11 | 2026-12-20 | Name the allowed Azure subscription in terraform.tfvars, which Git ignores, instead of using the active login. | The first deployment went to another subscription, because the terminal was signed in there. |
| D-12 | 2026-12-20 | Use one Standard_L2s_v4 node for AKS in dev, at about 2.25 NOK an hour. | It is the only 2-core size with 4 to 16 GB that Norway East offers this subscription. Sweden Central has nodes from 0.65 NOK an hour with quota, but would move the primary out of Norway and into the same country as the AWS standby. |
| D-13 | 2026-12-22 | Payment simulates the card payment and the refund. There is no provider and no webhook. A client chooses the outcome with simulatedOutcome, and an Idempotency-Key header makes retries safe. | School project. Replaces the verified provider webhook in docs/02 and docs/16. |
| D-14 | 2026-12-22 | MySQL and RabbitMQ may run in Docker for local testing (docker compose and the integration tests). The cloud still uses managed services only. | Project owner's decision. Amends D-07. |
| D-15 | 2026-12-23 | A booking is one parcel: a delivery, or a customer's return to a shop. It has a sender postcode, a recipient postcode and a weight. Booking refuses a postcode outside the delivery area and a parcel over 35 kg, and Payment then refunds the payment. The delivery area is synthetic: mainland Norway, without Svalbard (9170 to 9179). Shipment gives each booking a consignment number (NL and 12 digits), and Tracking is looked up by that number. Events carry postcodes and weight only, never names or street addresses. The v1 contracts were changed in place, because no version had been released. | The brief describes a parcel company with peaks at Black Week, Christmas and the January returns (docs/cloud-infrastructure-project-context.md). The first version used three-letter place codes such as OSL and BGO, which read as travel bookings. Several parcels are several bookings, to keep the PoC small. |

## Cost rules for the PoC

1. Finish and test everything possible locally before creating cloud resources.
2. Deploy only dev. Staging and prod stay as validated code and are described as a proposal in the report.
3. Create cloud resources for a test session, collect the evidence, then remove them after approval. Do not leave them running between sessions. Only the state storage and the budget alert stay.
4. Use the smallest size that can run the test, with a single node and no zone redundancy in dev.
5. Create budget alerts before the first billable resource. Alerts do not stop spending.
6. Review these before each apply, because they bill while idle: Application Gateway with WAF, VPN gateways, NAT gateways, the EKS control plane, Amazon MQ, RDS and DMS.
7. Run AWS and Azure together only for the replication and failover tests.

Any simplification made in dev for cost must be recorded here and listed as a gap from the production design.

## Open

| ID | Question | Needed before |
| --- | --- | --- |
| O-05 | Payment recovery targets and tolerance for shipment delay | Recovery testing |
| O-06 | On-premises address ranges. The Azure network uses 10.10.0.0/16, which must not overlap them. | VPN |
| O-07 | Milestone 1 group blueprint | Report comparison |
| O-08 | The service APIs have no authentication. They are only reachable inside the cluster today. | Public ingress |
| O-09 | Dead letters are logged as errors, but there is no alert and no tested replay procedure yet. | Monitoring |

## Results

| Date | Step | Observed result |
| --- | --- | --- |
| 2026-12-20 | State storage | 8 resources created by Terraform. Bootstrap state moved to Azure and matches the original. A plan was refused while the state was locked. Anonymous download was refused (HTTP 409). Account keys are disabled. |
| 2026-12-20 | Azure dev network | 25 resources created by Terraform. A plan afterwards showed no changes. Subnets and firewall rules were read back from Azure. Traffic between subnets has not been tested, because nothing runs there yet. |
| 2026-12-20 | Redeployment | Both steps above first ran in the wrong subscription. They were deployed again in the project subscription, with the same 8 and 25 resources. The state move, lock test, anonymous access test and no-change plans all passed again. |
| 2026-12-22 | Azure dev AKS and registry | 6 resources created by Terraform in 9 min 13 s. AKS accepted Standard_L2s_v4, with Kubernetes 1.36.6 and one Ready node. A plan afterwards showed no changes. tests/smoke/aks-smoke.sh passed 6 of 6: no public API address, the API name does not resolve on the internet, admin login without Entra ID refused, registry admin off, a pod started from the private registry, and a second pod got HTTP 200 through the service name. The first run failed because the test called the app before it was ready. The test was fixed, not the cluster. |
| 2026-12-22 | Azure dev removed | terraform destroy removed the dev network, AKS and registry. Only rg-nerdy-tfstate is left. The dev state has 0 resources. |
| 2026-12-22 | Unit tests | 19 of 19 passed: the published events match their JSON Schemas, invalid events are rejected, and payment requests are validated. |
| 2026-12-22 | Local acceptance tests | 10 of 10 passed in three runs in a row (tests/IntegrationTests, real MySQL 8.4 and RabbitMQ 4.2 in Docker). Covered: the full journey with one journey ID and one trace ID; retried payment requests; a redelivered event and the same payment under a new event ID; failed booking with refund; declined payment; invalid requests; a Shipment backlog of 5 processed after a restart; a malformed event dead-lettered at once; a failing event dead-lettered after 3 attempts; a payment accepted while RabbitMQ was stopped and delivered after it restarted. Not yet run in Azure. |
| 2026-12-22 | Local docker compose | All four services ready. tests/smoke/local-journey.sh: OSL to BGO reached tracking; OSL to TOS failed the booking and refunded the payment. The first test run failed because Docker Desktop cannot run a shared script, so the MySQL init script is now copied into the container. |
| 2026-12-23 | Unit tests after D-15 | 28 of 28 passed. New checks: delivery and return events match their schemas, both failure reasons are allowed, and Payment rejects a bad booking type, postcode or weight but leaves the business rules to Booking. |
| 2026-12-23 | Local acceptance tests after D-15 | 12 of 12 passed in three runs in a row, about 12 s each. The full journey ran for a delivery and for a return, each reaching tracking by consignment number with one journey ID and one trace ID. A parcel to Svalbard (9170) failed with OUTSIDE_DELIVERY_AREA and a 40 kg parcel with OVER_WEIGHT_LIMIT, and both payments were refunded. The other tests from 2026-12-22 passed again. |
| 2026-12-23 | Local docker compose after D-15 | Local data reset and services rebuilt. tests/smoke/local-journey.sh: a 2.5 kg delivery from 0150 to 5003 and a 0.8 kg return from 5003 to 0150 both reached tracking. Deliveries to 9170 and of 40 kg failed and were refunded. Booking type "pickup" was refused with HTTP 400. |
