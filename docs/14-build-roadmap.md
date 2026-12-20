# Implementation roadmap

Follow these phases in order. Complete local work while access or quotas are being resolved. Use a small dev deployment for the PoC and document production sizing separately.

## Phase 0: Prepare

1. Check existing repository instructions and installed tool versions.
2. Confirm cloud account access, region availability, quotas, permitted costs and on-premises CIDRs.
3. Create a decision log for unresolved choices. Obtain the Milestone 1 group blueprint for the divergence comparison.
4. Add .gitignore rules for state, plans, local credentials and .terraform/.

Exit when the scope, test environment and cost limits are documented.

## Phase 1: Local business flow

1. Implement minimal Payment, Booking, Shipment and Tracking services with test data.
2. Start local MySQL and RabbitMQ using a reproducible local environment.
3. Add versioned events, outbox/inbox handling, retries and dead letters.
4. Test success, duplicate delivery, failed booking and compensation.
5. Add structured logs and trace context.

Exit when the full journey passes automatically and duplicate delivery does not create a second booking.

## Phase 2: State bootstrap

1. Create the Azure state storage account and containers with bootstrap Terraform.
2. Configure RBAC, encryption, versioning and soft delete.
3. Migrate bootstrap state to the remote backend.
4. Create distinct dev Azure and AWS root configurations and backend keys.
5. Run format, validate and plan checks.

Exit when each root reads its own remote state and locking is verified.

## Phase 3: Azure primary

1. Provision VNet, subnets, NSGs, private DNS and approved connectivity.
2. Provision AKS, ACR, Key Vault, MySQL Flexible Server and private RabbitMQ.
3. Configure Application Gateway with WAF and private workloads.
4. Deploy Helm charts and configure secrets using workload identity.
5. Run end-to-end tests through the public ingress.

Exit when the Azure test journey works and public database access is denied.

## Phase 4: Delivery and operations

1. Configure GitHub OIDC trust and separate infrastructure/application workflows.
2. Build, scan and publish images to ACR and ECR.
3. Add staging checks, protected release approval and rollout gates.
4. Deploy OpenTelemetry collectors, dashboards, alerts and selected SIEM connectors.
5. Configure HPA, KEDA and cluster autoscaling.

Exit when a test release, alert and rollback are observable.

## Phase 5: AWS standby

1. Provision VPC, private subnets, EKS, ECR, RDS MySQL and Amazon MQ for RabbitMQ.
2. Configure ALB, WAF, IAM, CloudWatch and private connectivity.
3. Deploy the same compatible image versions with consumers and live writes disabled.
4. Verify a synthetic test in an isolated namespace.
5. Configure DNS endpoints and controlled failover routing.

Exit when the standby is ready without receiving live business traffic.

## Phase 6: Replication and recovery

1. Validate DMS support and configure CDC from each Azure database to its AWS target.
2. Replicate outbox and inbox records and monitor lag.
3. Implement write fencing, event replay and payment reconciliation.
4. Run controlled failover and failback. Record measured RTO and RPO.
5. Verify restoration from backups independently.

Exit when recovery results and remaining gaps are documented. A failed target is an input to redesign.

## Phase 7: Governance and measurement

1. Test policy rejection and least-privilege access.
2. Run baseline and stress/chaos benchmarks with synthetic data.
3. Capture cost reports, egress and workload allocation.
4. Test one rightsizing measure against SLOs.
5. Complete the evidence map and list remaining risks.

## Phase 8: Final submission

Integrate the design into the required report structure. Add sources, trade-offs, the group-blueprint comparison, reflection, AI verification and the video link. See docs/15-report-references.md.
