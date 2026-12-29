# Architecture decisions

## Proposed target

| Layer | Choice | Trade-off |
| --- | --- | --- |
| Cloud | Azure primary, AWS standby | More operational work and cross-cloud transfer |
| Platform | AKS and EKS | Portable containers, separate cluster operations |
| Events | RabbitMQ | Portable protocol, broker maintenance in Azure |
| Data | Azure MySQL Flexible Server and RDS MySQL | Managed databases, custom cross-cloud recovery |
| Delivery | Terraform, Helm, GitHub Actions | Repeatability, pipeline and state security work |
| Observability | OpenTelemetry, Azure Monitor, CloudWatch, Grafana | Better visibility, ingestion costs |
| Governance | Azure Policy, AWS SCPs and Config, Sentinel | Central oversight, Azure SIEM dependency |

RabbitMQ replaces Azure Service Bus and SQS references in older drafts. The Azure broker is self-managed on dedicated private VMs in the production design. AWS uses Amazon MQ for RabbitMQ. Use one broker for local/dev testing, and evaluate a three-node quorum cluster across zones for production. Validate the exact versions, quotas and costs.

## Network overview

DNS returns an address. Customer traffic connects to the selected public ingress. Private VPN connectivity carries approved hybrid and replication traffic.

~~~mermaid
flowchart TD
    W["Customer website / payment provider"] --> D["DNS lookup"]
    W --> A["Azure public ingress"]
    W -. "After controlled failover" .-> B["AWS public ingress"]
    D -. "Primary address" .-> A
    D -. "Standby address" .-> B
    subgraph AZ["Azure Norway East"]
        A --> K["Private AKS workloads"]
        K <--> Q["Private RabbitMQ"]
        K <--> M[("MySQL databases")]
    end
    subgraph AW["AWS Stockholm"]
        B --> E["Private EKS workloads"]
        E <--> R["Amazon MQ RabbitMQ"]
        E <--> N[("RDS MySQL databases")]
    end
    M -. "Private CDC" .-> N
    L["On-premises Warehouse / ERP"]
    K <-->|"VPN + ACL"| L
    E <-->|"VPN + ACL"| L
~~~

This is a logical view. DNS is not a traffic proxy. The Azure ingress is Application Gateway with WAF. AWS uses an ALB with AWS WAF. Public ingress must not expose databases, brokers or Kubernetes APIs.

Use Route 53 with controlled failover as the proposed DNS choice to reduce Azure management dependency during an Azure outage. Azure Traffic Manager can also route to external endpoints and was the earlier plan. DNS cache and health checks affect recovery time. Enforce write authority independently of DNS.

## Business events

~~~mermaid
flowchart TD
    P["Payment verified"] -->|"PaymentCompleted"| Q["RabbitMQ"]
    Q --> B["Booking"]
    B -->|"BookingConfirmed"| Q
    Q --> S["Shipment"]
    S -->|"ShipmentProcessed"| Q
    Q --> T["Tracking"]
    Q -->|"ShipmentProcessed"| P
~~~

Declare explicit exchanges, routing keys and durable queues so each consumer receives its own relevant events. This diagram shows logical flow. Services publish events and consume only their subscriptions. Tracking starts after ShipmentProcessed.

Verify payment-provider webhook signatures and payment status before recording success. Handle delayed or duplicate webhooks. Never store raw card data. A failed booking after payment needs a documented refund or cancellation workflow.

## Data ownership

Each workload owns its database and credentials. Start with four logical databases on a managed MySQL server per cloud and environment. A shared server is cheaper but shares capacity and failure scope. Split servers when risk or measured load warrants it. Other services obtain data through APIs or events.

## Residual risks

Cross-cloud recovery is not automatic. Database lag, event replay, failed identity federation, DNS caching and unavailable on-premises dependencies can prevent the target RTO/RPO. Test the complete journey and record the observed limits.
