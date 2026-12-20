# Network and identity

## Network design

Allocate non-overlapping CIDRs after checking the on-premises address plan. Example only

| Network | Example range | Purpose |
| --- | --- | --- |
| Azure VNet | 10.10.0.0/16 | AKS, ingress, broker, private MySQL, VPN |
| AWS VPC | 10.20.0.0/16 | EKS, ALB, Amazon MQ, RDS, VPN |
| On-premises | Discover existing ranges | Warehouse and ERP |

Use separate subnets for ingress, application nodes, databases, brokers and connectivity where supported. Place EKS nodes and RDS in private subnets. Use security groups and Azure NSGs to restrict network paths. Size pod and node address ranges for scaling.

## Connectivity

- Internet clients reach only approved HTTPS ingress endpoints.
- AKS and EKS reach their local broker and database over private paths and TLS.
- Establish redundant site-to-site VPN connectivity from each cloud to the data centre. Use approved API interfaces through an anti-corruption layer.
- Establish private Azure-to-AWS routing for CDC and approved recovery traffic. Configure route tables, firewall rules and DNS resolution explicitly.
- Use private DNS resolution for private endpoints. Test routes in both directions and verify that public database access is denied.
- Limit CDC access to the necessary source data and replication endpoints.

Use private access to Kubernetes APIs. Deployment runners need network reachability to those APIs and to the state backend. Use isolated, appropriately scoped runners where required. Never run untrusted pull-request code with production credentials.

## Identity

- Human access uses federated identity, MFA and least privilege.
- Developers deploy to dev/staging. An independent reviewer approves critical production changes.
- Finance receives read-only cost visibility. Platform engineers manage infrastructure. Security responders receive scoped investigation access.
- GitHub Actions uses OIDC to assume short-lived Azure and AWS roles, constrained to the correct repository, branch and environment.
- AKS uses Microsoft Entra Workload ID. EKS uses Pod Identity or IRSA with service-specific roles.
- Store database credentials and broker credentials in Key Vault or AWS Secrets Manager. Rotate them and restrict each workload to its own secrets.

## Trade-offs

Private connectivity improves isolation and adds DNS, routing and runner complexity. Enforce network and identity checks in staging. Retain controlled emergency access and audit its use.
