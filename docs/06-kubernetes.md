# Kubernetes application platform

## Deployment

Run the same versioned OCI images on AKS and EKS. Store images in ACR and ECR, verifying the image digest after copying. Use Helm charts with environment-specific values. Store no credentials in Helm values.

Each service needs a Deployment, resource requests and limits, readiness and liveness probes, a Service where it accepts traffic, a scoped service account and network policies. Enable rolling updates and define disruption budgets for critical workloads. Run as non-root and use read-only filesystems where compatible.

Use namespaces per environment or workload boundary. Keep public ingress in the cloud gateway. Protect Kubernetes API access. Set replicas and topology spread for availability, with sufficient node capacity.

## Scaling

| Workload | Proposed scaling | Constraint |
| --- | --- | --- |
| Booking | HPA on CPU or measured request metrics | Database connections |
| Tracking | HPA on CPU or measured request metrics | Read capacity |
| Shipment | KEDA RabbitMQ scaler | Broker and database throughput |
| Payment | HPA with bounded concurrency | Provider limits and idempotency |

Configure cluster autoscaling for node pools. KEDA can scale based on queue length. Set minimum and maximum replicas, cooldowns and database connection budgets. Validate behaviour during 10–15x traffic spikes.

## Standby

Deploy compatible workloads to EKS with business consumers disabled and write access gated. Use a synthetic test namespace for standby checks. Warm critical services and validate that capacity can increase within the RTO. Ensure scheduled jobs and payment processing cannot run twice.

## Checks

- Helm lint and template rendering succeed.
- Pods become ready and recover after a restart.
- A failed readiness check removes a pod from service traffic.
- A queue load test scales Shipment within configured limits.
- Standby cannot write or consume live business work before failover.

Trade-off: more replicas improve resilience but increase cost and downstream pressure.
