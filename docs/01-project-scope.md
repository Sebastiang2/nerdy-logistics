# Project scope

## Business requirements

Nerdy Logistics is a Norwegian logistics company moving from an on-premises estate toward a hybrid, multi-cloud customer platform.

- Booking and Tracking face seasonal traffic spikes of 10–15 times normal demand.
- Booking and Tracking require 99.9% availability. The proposed internal SLO is 99.95% to leave operating margin.
- Shipment processing must survive a regional loss.
- Customer data must be handled under GDPR and Norwegian locality expectations.
- The CFO needs workload-level cost visibility and evidence of optimisation.
- Warehouse and legacy ERP remain on-premises for at least two years.

## Architecture scope

Payment, Booking, Shipment and Tracking are independently deployable workloads. Payment is an integration boundary proposed for the website payment flow. Confirm payment and customer data recovery targets with the business.

Azure hosts the primary platform. AWS is a warm standby for critical workloads. Terraform provisions both. AKS and EKS host the same application images. RabbitMQ handles business events. Each workload owns a logical MySQL database.

## Constraints and assumptions

The target is a design and a demonstrable PoC. A student prototype does not establish production compliance, availability or recovery targets on its own.

Norway East access can be restricted. Check subscription access, quotas, service availability and approved data locations before deployment. AWS Stockholm is in Sweden. Confirm that cross-border processing and the selected services satisfy the company's requirements.

The original Milestone 1 group blueprint has not been supplied in this handoff. Obtain it before writing the required divergence comparison. The existing milestones provide proposed targets and examples, not proof that the final architecture meets them.
