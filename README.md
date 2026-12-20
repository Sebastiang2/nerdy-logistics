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

## Scope of this handoff

These files are specifications and instructions. No infrastructure, deployment, benchmark or recovery test has been run as part of this handoff. The implementation agent must record what it actually builds and measures.
