# Governance and incident response

## Guardrails

| Control | Azure | AWS |
| --- | --- | --- |
| Prevent forbidden configurations | Azure Policy deny where supported | SCPs and IAM controls |
| Detect non-compliance | Azure Policy audit | AWS Config |
| Identity | Entra ID and workload identity | IAM Identity Center, IAM and Pod Identity |
| Security detection | Defender for Cloud | GuardDuty |
| Audit | Activity Logs | CloudTrail |
| SIEM | Microsoft Sentinel | Selected logs forwarded to Sentinel |
| Secrets | Key Vault | Secrets Manager |

Require private databases, encryption, approved regions, least privilege, protected production pipelines and consistent workload/environment/owner tags. SCPs limit permissions; IAM policies grant access. Test policies in staging before enforcement. Policy coverage varies by resource type.

Automate safe, reversible fixes such as known-owner tags. Escalate disruptive changes to a human. Record exceptions with an owner, reason and expiry.

## Access and duties

Developers work in dev and staging. An independent reviewer approves critical production releases. Platform engineers manage infrastructure using temporary elevated access when needed. Security responders investigate alerts. Finance has read-only cost access. Management sees high-level reports. Use MFA and remove access promptly when staff leave or change roles.

## Incident process

Detect, triage, contain, investigate, recover, verify and review. Assign an incident lead, technical responder and communications owner for serious incidents. Coordinate changes and record the timeline.

| Severity | Example | Response |
| --- | --- | --- |
| SEV1 | Booking unavailable or major data exposure | Immediate on-call escalation and incident lead |
| SEV2 | Significant Tracking degradation | On-call engineer and service owner |
| SEV3 | Limited shipment delay | Investigate based on impact and agreed support hours |
| SEV4 | Minor monitoring issue | Normal backlog |

These are proposed levels. Define escalation times and on-call coverage with the business. Track MTTD, MTTR, SLO attainment and repeated incidents.

## Runbook A: Booking traffic incident

1. Confirm customer impact using request metrics and traces.
2. Inspect WAF and traffic logs. Distinguish legitimate seasonal load from an attack.
3. Apply an approved, targeted mitigation if justified. Check that legitimate requests still work.
4. Verify successful bookings and latency recover. Escalate if the impact persists.
5. Record the timeline and review the response.

WAF handles application-layer controls. Cloud DDoS services address supported network-layer threats. Test mitigations and avoid arbitrary blanket rate limits.

## Runbook B: Suspected compromised image

1. Identify affected image digests and workloads. Preserve relevant evidence.
2. Contain affected workloads and assess credential or data exposure.
3. Deploy a verified known-good image through the approved pipeline. Rotate exposed credentials as needed.
4. Investigate the build and registry history, verify health and review the incident.

## Runbook C: Shipment backlog

1. Check RabbitMQ queue age, depth, dead letters and consumer logs.
2. Distinguish capacity shortage from bad messages or database failure.
3. Scale consumers within tested limits only if capacity is the constraint.
4. Isolate repeatedly failing messages. Replay safely after fixing the cause.
5. Verify backlog and processing delay return to normal.

## Runbook D: Cloud outage

Follow docs/09-disaster-recovery.md. Keep write authority and data reconciliation under incident control.

## Privacy and review

Involve the privacy lead or DPO where applicable for a suspected personal data breach. Notify the supervisory authority without undue delay and, where feasible, within 72 hours of awareness when required under GDPR. Document the risk assessment and decisions.

Hold blameless reviews for serious incidents. Assign each improvement an owner and deadline. A trade-off is a design choice; a residual risk is the vulnerability remaining after controls.
