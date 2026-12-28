# Benchmark and evidence

## Benchmark design

Use synthetic data in an isolated test environment. Record the application version, infrastructure size, load generator, test duration and measurement window.

1. Establish a steady-state baseline for Booking and Tracking.
2. Increase load progressively toward 10–15x baseline, within approved cost and capacity limits.
3. Run a stress or controlled failure experiment, such as pausing Shipment consumers and resuming them.
4. Measure throughput, valid request success rate, P95 latency, queue age, processing completion, scaling time and resource utilisation.
5. Compare results to the SLOs. Identify the bottleneck and capacity headroom. Record failures honestly.

Do not infer 99.9% monthly availability from a short benchmark. A single health-check latency is insufficient to establish P95 under load.

## Proposed regression gate

Compare a candidate to the recorded baseline under the same load and environment. Block releases for failed business invariants, duplicate bookings, unhandled messages or agreed latency and error-rate breaches. Choose a tolerable throughput regression from baseline variability. Store results and review thresholds before enforcing them.

## Evidence map template

| Claim | Evidence to collect | Status |
| --- | --- | --- |
| Reproducible infrastructure | Terraform plan and apply with resource names | Partly: state storage, then the dev network, AKS, Key Vault and MySQL, each applied from a reviewed plan and followed by a no-change plan (docs/17 results, last on 2026-12-28: 78 resources in 16 min 8 s, removed in 8 min 12 s). Dev has been rebuilt from nothing several times. Staging, prod and AWS not applied |
| Private data and secrets | MySQL unreachable from outside, TLS required, passwords only in Key Vault | Passed 2026-12-28: tests/smoke/azure-data-smoke.sh, 17 of 17, with the customer database (docs/17 results). Each service and the customer page logs in to its own database with its own user, shown by the journeys in AKS |
| Event flow | Trace and database records for one test booking | Local: passed 2026-12-23 with parcel bookings (docs/17 results). Azure: five journeys passed in AKS 2026-12-28, one of them through the customer page. A trace and database records from Azure are pending |
| Duplicate safety | Replay same event and verify one booking | Local: passed 2026-12-23 with parcel bookings (docs/17 results). Azure: pending |
| Automated checks | CI runs that block on failed tests, invalid Terraform, misconfigurations, vulnerable images or committed secrets | Local: passed 2026-12-25, each gate also shown to fail on a bad input (docs/17 results, D-20). A false pass found and fixed in the test scripts: a negated `grep -q` under pipefail (docs/17 results). GitHub, main after pull request 2 (ffb0f00, 2026-12-28): Services and Repository passed. Infrastructure failed there, because the Terraform lock files lacked checksums for Linux. With those added it passed (c8906ee, 2026-12-28) |
| Kubernetes deployment | The docs/06 checks: ready pods, restart recovery, readiness removing a pod from its Service, network policies, no credentials in Helm values | kind: passed 2026-12-25, 21 of 21 on a new cluster and again on upgrade, with the journeys run from a pod inside the cluster (tests/kind/kind-journey.sh, D-22 to D-24). With the customer page: passed 2026-12-28, 32 of 32 on a new cluster. Broken deploys stop early: passed 2026-12-28 in kind, 7 of 7 (tests/kind/deploy-failure.sh, D-33), and in AKS, where a deploy broken on purpose stopped after 47 s and showed the cause. Azure variant of the charts: 14 of 14 render checks and a server-side dry run passed (tests/helm/render-azure.sh, D-25). AKS: passed 2026-12-28, 17 of 17 with the customer page (helm/deploy-azure-dev.sh, D-26, D-27): workloads ready, passwords only from Key Vault as each workload's own identity, and five journeys from inside the cluster. Not yet run in AKS: restart, readiness and network policy probes |
| Scaling | KEDA queue load and replica count | Pending |
| Recovery | Failover timeline and last recovered transaction | Pending |
| Monitoring | Triggered alert and linked runbook | Pending |
| Governance | Policy denial and Finance read-only access | Pending |
| Cost | Actual spend and workload showback | Pending |
| Performance | Baseline and stress results | Pending |
| AI use | Screenshots and verification notes | Pending |

The owner took screenshots in the Azure session on 2026-12-25 (docs/17). They are not mapped to the claims above yet, and screenshots from 2026-12-28 are not confirmed (O-12). Every status above rests on command output recorded in docs/17. Use student-identifiable resource naming or user context in screenshots. Redact secrets and personal data. Add report page numbers and evidence IDs to the final map. Record which capabilities are proposed and which were demonstrated.
