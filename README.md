# Nerdy Logistics implementation handoff

This is the implementation blueprint for the Cloud Infrastructure semester project. It combines the design decisions in the supplied plan, Milestone 3, Milestone 4 and the final submission brief. It describes a proposed production architecture and a smaller, measurable proof of concept (PoC).

## Start here

1. Read CLAUDE.md and the numbered documents in docs/ in order.
2. Build a local end-to-end event flow first, then provision a small Azure dev environment.
3. Add the AWS standby, replication and controlled recovery after the primary flow works.
4. Record actual results in the evidence map. Keep proposals separate from verified results.

## Document map

| File | Purpose |
| --- | --- |
| docs/01-project-scope.md | Assignment requirements, assumptions and boundaries |
| docs/02-architecture.md | Final design, network and event diagrams |
| docs/03-network-security.md | Private networks, connectivity and identity |
| docs/04-data-messaging.md | MySQL, RabbitMQ, events and reliability |
| docs/05-terraform-state.md | Repository, modules, roots, Azure Blob state and bootstrap |
| docs/06-kubernetes.md | AKS, EKS, Helm and scaling |
| docs/07-cicd.md | GitHub Actions, release gates and rollback |
| docs/08-migration.md | Strangler Fig, CDC, cutover and rollback |
| docs/09-disaster-recovery.md | RTO/RPO, cross-cloud recovery and failback |
| docs/10-observability.md | Metrics, logs, traces, alerting and SIEM |
| docs/11-governance-incidents.md | Guardrails, RBAC and response runbooks |
| docs/12-cost-sustainability.md | FinOps, showback, egress and sustainability |
| docs/13-benchmark-evidence.md | Benchmark, PoC tests and evidence map |
| docs/14-build-roadmap.md | Ordered implementation tasks and exit criteria |
| docs/15-report-references.md | Submission checklist, remaining decisions and primary sources |
| docs/16-implementation-contracts.md | Event contracts, ownership and acceptance tests |
| docs/17-decision-log.md | Decisions made during the build, cost rules and open questions |
| docs/cloud-infrastructure-project-context.md | The course brief: scenario, report sections, grading rubric and evidence checklist |

## Run locally

Needs Docker Desktop and the .NET 10 SDK. MySQL and RabbitMQ run in containers for local testing only; the cloud uses managed services.

```bash
cp .env.example .env                              # then change the three passwords
docker compose up -d --build --wait               # MySQL, RabbitMQ and the four services
tests/smoke/local-journey.sh                      # delivery: 2.5 kg from 0150 Oslo to 5003 Bergen
tests/smoke/local-journey.sh return 5003 0150     # a customer returns a parcel
tests/smoke/local-journey.sh delivery 0150 9170   # Svalbard is outside the delivery area: refunded
tests/smoke/local-journey.sh delivery 0150 5003 40  # over 35 kg: refunded
docker compose down -v                            # stop and delete the local data
```

A customer books and pays for one parcel. The parcel is a delivery, or a return to a shop:

```bash
curl -X POST localhost:8081/payments -H 'Content-Type: application/json' -d '{
  "customerReference": "cust-demo", "bookingType": "delivery",
  "senderPostcode": "0150", "recipientPostcode": "5003", "weightKg": 2.5,
  "amountMinor": 12900, "currency": "NOK"}'
```

Booking refuses a postcode outside the delivery area or a parcel over 35 kg, and Payment refunds the payment. Otherwise Shipment creates a consignment number such as `NL675545955408`, and Tracking shows the parcel's history under that number. The delivery area and the weight limit are synthetic (docs/17, D-15).

| Service | Address | Endpoints |
| --- | --- | --- |
| Payment | http://localhost:8081 | `POST /payments`, `GET /payments/{paymentReference}` |
| Booking | http://localhost:8082 | `GET /bookings/{bookingId}`, `GET /bookings?paymentReference=` |
| Shipment | http://localhost:8083 | `GET /shipments?bookingId=` |
| Tracking | http://localhost:8084 | `GET /tracking/{consignmentNumber}` |
| RabbitMQ admin | http://localhost:15672 | User `nerdy`, password from `.env` |

Payment is simulated: no provider is called and no money moves. Send `"simulatedOutcome": "failed"` for a declined payment, and an `Idempotency-Key` header to make retries safe. Every service has `/health/live` and `/health/ready`.

Tests:

```bash
dotnet test --project tests/UnitTests/UnitTests.csproj                # contracts and validation
dotnet test --project tests/IntegrationTests/IntegrationTests.csproj  # docs/16 acceptance tests, needs Docker
```

## Run in Azure (dev)

Copy `terraform.tfvars.example` to `terraform.tfvars` in `infrastructure/environments/dev/azure` and fill it in. With `admin_ips = []` Terraform works from any network, and your Entra ID login is what lets you in. List your IPv4 address there to lock Key Vault to it. Check that `az account show` names the project subscription, then:

```bash
cd infrastructure/environments/dev/azure
terraform apply                          # network, AKS, registry, Key Vault and MySQL, 15 minutes
../../../../tests/smoke/aks-smoke.sh     # checks the cluster
../../../../tests/smoke/azure-data-smoke.sh  # checks Key Vault and MySQL
terraform destroy                        # always at the end of a session
```

While it exists, dev costs about 3.10 NOK an hour: AKS about 2.80 and MySQL about 0.26. Terraform generates the database passwords and keeps them only in Key Vault, never in the state. See docs/17-decision-log.md for decisions and test results.

## Scope of this handoff

These files are specifications and instructions. No infrastructure, deployment, benchmark or recovery test has been run as part of this handoff. The implementation agent must record what it actually builds and measures.
