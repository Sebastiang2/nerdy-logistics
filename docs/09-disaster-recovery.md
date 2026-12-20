# Disaster recovery

## Recovery strategy

Azure is primary. AWS is warm standby for critical services. Use pilot light for Shipment only if the business accepts its delay and the end-to-end workflow still meets its commitments. Otherwise maintain warm consumers in readiness. Backup and restore remains necessary for corruption and accidental deletion.

| Workload | Target RTO | Target RPO |
| --- | --- | --- |
| Booking | 8 min | 1 min |
| Tracking | 8 min | 5 min |
| Shipment | 60 min | 15 min |
| Customer data | 8 min | 1 min |
| Payment | Propose 8 min | Propose 1 min |

These are planning targets from the prior design or explicit proposals. Confirm them with the business. RTO measures time to recover service. RPO measures the allowable recovery point gap. Neither is proven by infrastructure provisioning alone.

## Recovery sequence

~~~mermaid
flowchart TD
    A["Detect and assess outage"] --> B["Fence primary writers"]
    B --> C["Validate replicated data"]
    C --> D["Recover events and consumers"]
    D --> E["Verify AWS business journey"]
    E --> F["Switch DNS and scale"]
~~~

1. On-call assesses impact and declares recovery with the incident lead.
2. Prevent concurrent writers. Design an independent write-authority and fencing mechanism that fails closed during network partitions. DNS alone cannot fence old clients. If fencing cannot be established, stop writes and escalate.
3. Stop forward CDC at a known checkpoint when safe. Assess lag, data consistency and any lost transactions. Enable the AWS write path only after authority is transferred.
4. Replay required events from replicated retained outbox records. Use inbox deduplication and handle events whose processing status is uncertain. Reconcile external payment records.
5. Start consumers, verify readiness and run a synthetic customer journey. Only then enable AWS routing. Gate production traffic on readiness and write authority.
6. Scale AWS to the measured demand. Record detection, decision, fencing, replay, routing and service restoration times.

Asynchronous CDC can lose recently committed transactions. If the primary is unavailable, the most recent committed point may be unknown. State the uncertainty and reconcile with independent records. RTO includes DNS caching and operational decisions.

## Failback

Keep the AWS writer authoritative until the Azure database is rebuilt or synchronised and validated. Stop conflicting writes, perform final reconciliation, transfer authority, then switch routing. Test reverse replication or another tested data transfer path in advance. Do not resume old forward CDC against diverged data.

## Tests and risks

Measure end-to-end RTO and RPO in a controlled exercise, including messages and external effects. Test backups separately. Keep recovery instructions and access available during an Azure outage. The Terraform backend is in Azure, so pre-provision AWS recovery resources and maintain independent recovery copies of state and runbooks.

Trade-off: warm standby costs money continuously. Pilot light costs less but adds startup time. Dual-cloud operation introduces replication, egress and split-brain risk.
