# Final report and references

## Required structure

1. 01 Executive summary for the Nerdy Logistics board, maximum one page.
2. 02 Introduction.
3. 03 Main part, integrating architecture, network, platform, multi-cloud, migration, DR, operations, automation and governance.
4. 04 Summary and conclusions, with the reflective video link at the end.
5. 05 References in APA 7.
6. Completed submission checklist and evidence map after references. No other appendices.

The brief sets a maximum of 5,000 words excluding the executive summary, table of contents, checklist, evidence map, citations and references. Check the final brief before submission.

## Checklist

- [ ] One coherent final PDF with all architecture decisions justified.
- [ ] Trade-offs and residual risks per chapter, including improvements possible with more time or budget.
- [ ] Explain differences from the original Milestone 1 group blueprint.
- [ ] Baseline plus stress or chaos benchmark, interpreted against SLOs with actual results and headroom.
- [ ] Implementable performance regression gate.
- [ ] Actual spend analysis, workload showback or chargeback, FinOps cadence and egress guardrails.
- [ ] Sustainability measures and targets tied to reliability.
- [ ] Future-proofing through contract-first interfaces, portability and federation.
- [ ] Edge computing relevance for fleet or terminal operations and container hardening.
- [ ] Personal reflection on delivery models, operating maturity, skill gaps and next steps.
- [ ] AI use section with real screenshots, verification and lessons learned.
- [ ] Matching in-text citations and APA references. Cite reputable primary sources at decision points.
- [ ] Reflective video, maximum 3:00, face visible in picture-in-picture, uploaded to Noroff SharePoint with an accessible link.
- [ ] Evidence map includes actual report pages and attributable screenshots.

## Source starting points

Verify each source and record the page author and update date for APA formatting. Course materials guide the work but the assignment requests reputable validation of design decisions.

- HashiCorp Terraform Azure backend: https://developer.hashicorp.com/terraform/language/backend/azurerm
- HashiCorp Terraform automation: https://developer.hashicorp.com/terraform/tutorials/automation/automate-terraform
- GitHub OIDC: https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-cloud-providers
- Azure AKS workload identity: https://learn.microsoft.com/en-us/azure/aks/workload-identity-overview
- Azure MySQL Flexible Server: https://learn.microsoft.com/en-us/azure/mysql/flexible-server/overview
- AWS DMS Azure MySQL source: https://docs.aws.amazon.com/dms/latest/userguide/CHAP_Source.AzureDBMySQL.html
- Amazon MQ RabbitMQ: https://docs.aws.amazon.com/amazon-mq/latest/developer-guide/best-practices-broker-setup.html
- RabbitMQ reliability: https://www.rabbitmq.com/docs/reliability
- KEDA RabbitMQ scaler: https://keda.sh/docs/2.21/scalers/rabbitmq-queue/
- Strangler Fig: https://learn.microsoft.com/en-us/azure/architecture/patterns/strangler-fig
- Transactional outbox: https://learn.microsoft.com/en-us/azure/architecture/databases/guide/transactional-out-box-cosmos
- OpenTelemetry messaging traces: https://opentelemetry.io/docs/specs/semconv/messaging/messaging-spans/
- Azure Policy: https://learn.microsoft.com/en-us/azure/governance/policy/overview
- AWS SCPs: https://docs.aws.amazon.com/organizations/latest/userguide/orgs_manage_policies_scps.html
- Microsoft Sentinel AWS connector: https://learn.microsoft.com/en-us/azure/sentinel/connect-aws
- AWS recovery strategies: https://docs.aws.amazon.com/wellarchitected/latest/framework/rel13-bp02.html
- EDPB personal data breaches: https://www.edpb.europa.eu/sme/assess-the-risks/data-breaches_en

## Open decisions

Confirm payment recovery objectives, the business tolerance for shipment delay, approved data locations, Norway East subscription access, broker sizing, private connectivity and write fencing. Confirm actual RTO/RPO and cost through tests. The group blueprint and current deployed evidence are required to complete the corresponding report claims.
