# CI/CD with GitHub Actions

## Separate workflows

1. Infrastructure validation on pull requests: terraform fmt -check, init -backend=false where appropriate, validate, security checks and policy tests.
2. Trusted infrastructure plan: initialise the correct backend, run plan and review the changes. Protect plan artefacts as sensitive.
3. Approved infrastructure apply: use the reviewed plan for the matching commit and root, with locking. Re-plan if stale.
4. Application delivery: unit and contract tests, build one image, scan it, push to ACR and ECR and verify digests.
5. Deploy to staging with Helm. Run integration, performance and recovery smoke tests.
6. Approve production release. Prepare compatible EKS standby first or in a coordinated rollout, keeping consumers disabled. Canary the AKS release and evaluate health.
7. Stop or roll back on failed gates. Record the release and notify the on-call team.

Use reusable workflows, protected branches and separate deployment identities. Restrict OIDC trust to the intended repository and environment. Pin third-party actions to reviewed commit SHAs. GitHub deployment approval features depend on the repository plan and visibility; use an appropriate protected approval mechanism.

## Gates

Proposed gates include passing tests, no unresolved critical image findings, valid event contracts, no duplicate bookings and Booking/Tracking P95 under 200 ms at the agreed load. Define a baseline and acceptable regression before enabling a performance gate. Use enough traffic and time to assess canary error rates.

Use an ingress controller or supported traffic-splitting mechanism for canaries. Kubernetes Deployment rollout alone does not guarantee a specific traffic percentage. Check both business outcomes and application health.

## Rollback

Stop the rollout on failure. Restore the previous verified image and Helm release where schema compatibility allows it. Validate queue processing and SLO signals. Database changes and external side effects require a separate reconciliation plan. Use expand/contract migrations.

## Workflow safety

Untrusted pull requests must not receive production credentials. Use scoped ephemeral runners for private APIs. Never publish secrets or state in logs. Schedule Terraform drift checks for review and avoid automatic production applies for unexplained drift.

Trade-off: automated releases reduce manual steps but require maintained tests, credentials and rollback procedures.
