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
docker compose up -d --build --wait               # MySQL, RabbitMQ, the four services and the customer page
tests/smoke/local-journey.sh                      # delivery: 2.5 kg from 0150 Oslo to 5003 Bergen
tests/smoke/local-journey.sh return 5003 0150     # a customer returns a parcel
tests/smoke/local-journey.sh delivery 0150 9170   # Svalbard is outside the delivery area: refunded
tests/smoke/local-journey.sh delivery 0150 5003 40  # over 35 kg: refunded
docker compose down -v                            # stop and delete the local data
```

A local database created before the customer page existed has no customer database. Run `docker compose down -v` once, which deletes the local test data, and start again.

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
| Customer page (web) | http://localhost:8080 | `/`, `/spor?nummer=`, `/ny-konto`, `/logg-inn`, `/send`, `/kvittering/{paymentReference}`, `/mine-pakker` and `/min-konto`, in Norwegian. The only part a customer sees (D-30) |
| Payment | http://localhost:8081 | `POST /payments`, `GET /payments/{paymentReference}` |
| Booking | http://localhost:8082 | `GET /bookings/{bookingId}`, `GET /bookings?paymentReference=`, `GET /customers/{customerReference}/bookings` |
| Shipment | http://localhost:8083 | `GET /shipments?bookingId=`, `GET /shipments/by-bookings?bookingId=` |
| Tracking | http://localhost:8084 | `GET /tracking/{consignmentNumber}` |
| RabbitMQ admin | http://localhost:15672 | User `nerdy`, password from `.env` |

To read the services' metrics, start the platform with Prometheus as well and open http://localhost:9090:

```bash
docker compose -f compose.yaml -f compose.monitoring.yaml up -d --build --wait
```

| Question | Query |
| --- | --- |
| Requests by service, route and status | `sum by (job, http_route, http_response_status_code) (http_server_request_duration_seconds_count)` |
| Share of Tracking's answers within 200 ms | `sum(http_server_request_duration_seconds_bucket{job="nerdy-logistics/tracking", le="0.2"}) / sum(http_server_request_duration_seconds_count{job="nerdy-logistics/tracking"})` |
| Average wait for a consignment number, in seconds | `nerdy_parcel_wait_seconds_sum / nerdy_parcel_wait_seconds_count` |
| The oldest parcel still waiting, in seconds | `max(nerdy_parcel_oldest_wait_seconds)` |

Payment is simulated: no provider is called and no money moves. Send `"simulatedOutcome": "failed"` for a declined payment, and an `Idempotency-Key` header to make retries safe. Every service has `/health/live` and `/health/ready`.

Tests:

```bash
dotnet test --project tests/UnitTests/UnitTests.csproj                # contracts and validation
dotnet test --project tests/IntegrationTests/IntegrationTests.csproj  # docs/16 acceptance tests, needs Docker
```

## Run on Kubernetes locally (kind)

The Helm charts are tested on a local kind cluster before they go to AKS. It needs Docker Desktop, kind 0.33.0, Helm 4.3.3 and kubectl (tested with 1.36.1). It is free.

```bash
tests/kind/kind-journey.sh          # create the cluster, build the images, install, run 32 checks (about 3 minutes)
KUBE_CONTEXT=kind-nerdy-logistics tests/helm/render-azure.sh  # check the Azure variant of the charts (14 checks)
tests/kind/kind-journey.sh delete   # delete the cluster
```

To open the customer page from the cluster, run this and go to http://localhost:8090. It goes around the network policies, so it is for looking only:

```bash
kubectl --context kind-nerdy-logistics -n nerdy-logistics port-forward svc/web 8090:8080
```

A cluster made before the customer page lacks its database. The script says so and stops; delete that cluster and run again. `CLUSTER=name` in front of the script uses another cluster.

| Chart | What it installs |
| --- | --- |
| `helm/rabbitmq` | One RabbitMQ node with its own disk, for dev and tests. Production runs RabbitMQ on private VMs (D-22) |
| `helm/nerdy-logistics` | The four services and the customer page, each with its own service account, Service and network policy. A job that runs before every install and upgrade creates each service's MySQL user (D-24) |

The services read their passwords from files in `/run/secrets/nerdy-logistics`, never from the pod spec or the Helm values (D-23). In kind the files come from Kubernetes Secrets that the script generates. In Azure the Key Vault CSI driver writes them, signed in as the workload's own identity, and Kubernetes keeps no copy (D-25). The MySQL in `tests/kind/mysql.yaml` is a test stand-in only, like the one in compose. The real databases are in Azure MySQL.

The script checks that the pods are ready under the restricted Pod Security Standard, that deliveries and returns reach tracking, and that refused parcels are refunded. The journeys run from a pod inside the cluster (`tests/smoke/cluster-journey.sh`), the same way as in AKS. It also checks that a deleted pod comes back, that Booking leaves its Service while MySQL is down, and that network policies refuse unlisted pods. One journey goes through the customer page like a browser (`tests/smoke/customer-journey.sh`): sign up, send, get the number, track as a visitor, and delete the account. Its pod may reach only the page.

Only the customer page may call the four APIs, and it has no access to RabbitMQ, not even the password. In Azure it has no public address before the gateway comes (docs/17, D-28), so there too a pod in the cluster tests it.

`tests/helm/render-azure.sh` needs no Azure. It renders both charts with the Azure values (`helm/values/dev-azure/`) and made-up values in place of `terraform output` (`tests/helm/*.azure-placeholders.yaml`). It checks that every pod gets its passwords from Key Vault as its own identity, verifies the MySQL certificate, and pulls only from the registry. With `KUBE_CONTEXT` set, the kind API server also validates every manifest against the restricted Pod Security Standard.

## Run in Azure (dev)

Copy `terraform.tfvars.example` to `terraform.tfvars` in `infrastructure/environments/dev/azure` and fill it in. With `admin_ips = []` Terraform works from any network, and your Entra ID login is what lets you in. List your IPv4 address there to lock Key Vault to it. Check that `az account show` names the project subscription, then:

```bash
cd infrastructure/environments/dev/azure
terraform apply                          # network, AKS, registry, Key Vault, MySQL and identities, 15 minutes
../../../../tests/smoke/aks-smoke.sh     # checks the cluster
../../../../tests/smoke/azure-data-smoke.sh  # checks Key Vault and MySQL
../../../../helm/deploy-azure-dev.sh     # builds, pushes and installs the services and RabbitMQ, then checks
../../../../helm/deploy-azure-dev.sh test    # runs the checks and journeys again
terraform destroy                        # always at the end of a session
```

`helm/deploy-azure-dev.sh` stops unless `az` is set to Azure subscription 1 and the cluster is running. Then it:

1. Copies the pinned MySQL, RabbitMQ and curl images into the registry and checks that their digests match. AKS pulls only from the registry.
2. Builds the images of the four services and the customer page for the AKS nodes (linux/amd64) and pushes them. The tag is the commit, plus `-dirty-<time>` when there are uncommitted changes, so a tag never changes content.
3. Writes the values that come from `terraform output`: the registry, the MySQL host, the vault, the tenant and the client IDs. None of them is secret.
4. Runs `helm/aks-install.sh` inside the cluster through `az aks command invoke`, because the API is private. That script installs both charts, waits for db-setup and the rollouts, and runs 17 checks. These include that the namespace holds no Kubernetes Secret apart from Helm's own records, that each of the seven workloads has its own identity, that Key Vault mounted the passwords, the four journeys, and a customer's journey through the page.

A deploy that cannot succeed stops within 5 minutes and prints which pod failed, why, the recent events and the end of its log (D-33). `tests/kind/deploy-failure.sh` breaks a deploy in the kind cluster on purpose and checks that. It runs after `kind-journey.sh` and takes about 3 minutes.

No password passes through the script. The first full run in Azure passed 15 of 15 in about 2 minutes (docs/17). With the app running, the single node has room for one `az aks command invoke` at a time, so do not use Run command in the portal while the script runs. In Azure the services skip only the online certificate revocation check, because they have no internet access. The certificate chain and host name are still checked (D-27).

While it exists, dev costs about 3.10 NOK an hour: AKS about 2.80 and MySQL about 0.26. Terraform generates the database and RabbitMQ passwords and keeps them only in Key Vault, never in the state. Each workload in the cluster gets its own Azure identity, which may read only its own passwords (D-25). These identities cost nothing. See docs/17-decision-log.md for decisions and test results.

## Continuous integration

GitHub Actions runs three workflows on every push, on pull requests from forks, and on demand. None of them has cloud credentials, so none can plan, apply or deploy (D-20). A workflow fails when any of its checks fails.

| Workflow | Job | Fails when |
| --- | --- | --- |
| Infrastructure | Terraform format and validate | Code is not formatted, a root does not match its lock file, or any root or module is invalid (`infrastructure/validate.sh`) |
| Infrastructure | Trivy misconfiguration scan | Trivy finds a HIGH or CRITICAL misconfiguration in the Terraform code or the Helm charts that `.trivyignore.yaml` does not accept. All findings are listed afterwards |
| Services | Build and test | A locked package changed, the build has a warning, or a unit or acceptance test fails |
| Services | Deploy to kind and test | `helm lint` fails, any of the 32 checks in `tests/kind/kind-journey.sh` fails on a throwaway kind cluster, or any of the 14 checks of the Azure variant in `tests/helm/render-azure.sh` fails |
| Services | Build and scan images | An image does not build, or has a HIGH or CRITICAL vulnerability with a fix available |
| Repository | Workflows, scripts and secrets | actionlint or ShellCheck reports a problem, or Trivy finds something that looks like a secret |

Every action, tool image and downloaded tool (kind, Helm, kubectl) is pinned to a commit, image digest or checksum.

To run the same checks locally:

```bash
infrastructure/validate.sh
trivy config --severity HIGH,CRITICAL --exit-code 1 --ignorefile .trivyignore.yaml infrastructure
trivy config --severity HIGH,CRITICAL --exit-code 1 --helm-values tests/kind/nerdy-logistics.values.yaml --helm-set image.tag=ci helm
tests/kind/kind-journey.sh
KUBE_CONTEXT=kind-nerdy-logistics tests/helm/render-azure.sh
```

An accepted finding belongs in `.trivyignore.yaml` with the decision that accepts it.

Run the secret scan locally only on what Git would commit, as CI does. The working folder also holds local Terraform state, which Git ignores and which contains storage account keys:

```bash
D=$(mktemp -d); git ls-files -co --exclude-standard -z | xargs -0 tar -cf - | tar -xf - -C "$D"
trivy fs --scanners secret --exit-code 1 "$D"; rm -rf "$D"
```

## Scope of this handoff

These files are specifications and instructions. No infrastructure, deployment, benchmark or recovery test has been run as part of this handoff. The implementation agent must record what it actually builds and measures.
