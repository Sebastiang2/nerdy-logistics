# Implementation instructions

Build the Nerdy Logistics cloud infrastructure project using the numbered documents in docs/. Read README.md and 01-project-scope.md first, then the documents relevant to the current phase.

## Working approach

- Implement incrementally, with a runnable local test path before cloud provisioning.
- Use Terraform for cloud infrastructure, Helm for Kubernetes application releases, and GitHub Actions for CI/CD. Avoid managing the same resource from both Terraform and Helm.
- Use RabbitMQ throughout. Older source diagrams mentioned Azure Service Bus and SQS; replace those references in the final design and runbooks.
- Azure Norway East is the primary proposal. AWS eu-north-1 is warm standby for critical services. Keep Warehouse and ERP on-premises for at least two years.
- Store Terraform state in Azure Blob Storage, with separate keys per cloud, environment and root. Treat state as sensitive.
- Use test payments, synthetic data and minimal-cost dev resources. Provisioning cloud resources incurs charges. Generate and review plans before any authorized apply. Do not deploy production resources or run destructive cleanup without explicit authorization.
- Keep standby consumers and writers disabled until controlled failover. Do not promote based only on DNS health.
- Record assumptions, actual test results, failures and remaining gaps. Never fabricate evidence or claim an RTO/RPO was achieved without measurement.
- Keep secrets, state, plans, credentials and customer data out of Git and logs.
- Add setup instructions and tests as code is implemented. Pin tested tool and provider versions and commit dependency lock files where supported.

## Initial deliverable

Implement the local event flow and tests, Terraform module/root skeletons, backend configuration examples and CI validation. Then follow docs/14-build-roadmap.md. If cloud credentials, quota or connectivity are missing, complete local work and document the exact blocker.
