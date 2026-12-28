# Cloud Infrastructure Course Project — AI Context

## Source and scope

- Source: *Expectations Cloud Infrastructure Course Project(2).pdf*, authored by Tom Drange.
- This file structures the final submission brief for use as AI context. It records the assignment requirements and scenario, without asserting that any implementation or evidence already exists.
- Page references below refer to the six-page source PDF.

## Assessment and deliverable

- The final submission is mandatory and determines the Cloud Infrastructure course grade on an A–F scale, with E the lowest passing grade.
- All four milestones are assumed approved. Assessment focuses on integration (what), justification (why), and evidence and proofs of concept (how).
- Produce one coherent final response to the client scenario. Integrate and supersede the milestone reports.
- Submit one PDF with these five sections in order.
  1. **01 – Executive summary for Nerdy Logistics** — maximum one page.
  2. **02 – Introduction**
  3. **03 – Main Part**
  4. **04 – Summary and Conclusions**
  5. **05 – References**
- Place the completed submission checklist and evidence map after References as the final part of the report. No other appendices.
- Maximum 5,000 words. The submission-format section explicitly excludes the executive summary, table of contents, checklist and evidence map, citations and references. Other passages mention only the table of contents and references as exclusions. Use the detailed submission-format list and flag the discrepancy if the count is close to the limit.
- Proof-of-concept screenshots must be attributable to the student, showing resource naming, user context, student ID or similar.
- Use matching APA in-text citations and reference entries. Cite at least one reputable source at each major design decision. The brief suggests approximately 15–25 references, with relevance and quality more important than volume.
- Acceptable sources include official vendor documentation, recognized standards and frameworks (such as NIST SP 800, ISO/IEC 27001/27017 and CIS Benchmarks), and peer-reviewed or reputable industry publications. Anonymous blogs, forum posts and AI chatbot outputs are not acceptable validation. Verify AI-assisted research against original sources and cite those originals. Course content need not be listed as a source.

## Client scenario

Nerdy Logistics AS is a mid-sized Norwegian logistics company running all services on-premises. Its board has approved a cloud transformation.

| Strategic driver | Requirement |
|---|---|
| Scalability | Booking and tracking traffic spikes 10–15× during Black Week, Christmas and January returns. Current on-premises infrastructure cannot absorb these peaks. |
| Availability | Booking and tracking must reach 99.9% availability. Shipment processing must survive loss of a region. |
| Cost control | The CFO requires transparent workload-level cost visibility and demonstrable optimization. |
| Compliance and portability | Customer data must respect GDPR and Norwegian data-locality expectations. Business-critical workloads must avoid hard lock-in to one provider. |

The warehouse system and legacy ERP must remain on-premises for at least two more years. The target is hybrid, with a multi-cloud dimension for the customer-facing platform. The group designs and justifies the transformation as the architecture team. Each student individually prototypes and operationalizes it.

### Departments and locations

| Department | Location | Employees |
|---|---|---:|
| Management | Kongsvinger | 2 |
| Management | Bodø | 2 |
| Technical support | Kongsvinger | 2 |
| Technical support | Bodø | 1 |
| Design | Kongsvinger | 5 |
| HR | Bodø | 2 |
| Finance | Kongsvinger | 2 |
| Consultants | Kongsvinger | 3 |
| Consultants | Bodø | 4 |
| Developers | Bodø | 3 |
| Developers | Kongsvinger | 2 |
| Sales | Kongsvinger | 2 |
| Sales | Bodø | 2 |

## Required report content

### Executive summary

Maximum one page for Nerdy Logistics. Briefly cover purpose, scope, key findings, conclusions and recommendations.

### Consolidated architecture and implementation

- Present the final architecture and network design, storage and application platform, multi-cloud and migration strategy, disaster recovery (DR), operations, automation and governance.
- Justify decisions in their final state and support them with appropriate proof-of-concept evidence.
- Discuss trade-offs and residual risks honestly in each chapter, including what would change with more time or budget and which risks remain open.
- Explain where and why the solution diverged from the original group blueprint from Milestone 1.
- Ensure demonstration work aligns with the scenario and claims can be traced to artifacts through the evidence map.

### Performance benchmarking

- Design and execute a steady-state baseline and one stress or chaos-style experiment as proof of concept.
- Interpret capacity, response-time and completion metrics against the chosen SLOs. Include meaningful numbers and discuss capacity headroom.
- Propose a concrete performance regression gate for the deployment pipeline.

### Operations, governance and FinOps

- Show monitoring, alerting and incident readiness against the SLOs.
- Demonstrate enforced governance guardrails and RBAC.
- Provide a final spend analysis for the environment and propose a FinOps cadence specifying who reviews what and how often.
- Define multi-cloud spend and egress guidelines and boundaries.
- Propose a workload-level billing transparency model using chargeback or showback.

### Sustainability

- Describe specific efficiency measures taken or proposed, including rightsizing, tiering, workload placement and locality.
- Include operating-model practices that reduce resource waste.
- Tie sustainability targets to SLOs and balance efficiency with reliability.

### Future-proofing and advanced topics

- Explain evolvability through contract-first interfaces, portability and federation.
- Assess edge computing and emerging trends for logistics, such as fleet telemetry and terminal operations.
- Describe container-security hardening in the context of the actual design.
- Connect relevant case-study lessons to design choices.

### Reflection and professional development

- Briefly map lessons learned to the course's delivery models and operating-model maturity.
- Assess individual skill gaps and provide an individual next-steps plan.

### Use of AI

- Include a section explaining how AI was used, how its output was verified, and what was learned.
- Support the explanation with text and screenshots.

### Reflective video

- Record a reflective video lasting no more than **3:00**. Even 3:01 exceeds the limit.
- Include picture-in-picture showing the student's face.
- Briefly overview the project, progress through the milestones and lessons learned. Include genuine reflection on the project.
- Upload the video to [Noroff SharePoint](https://noroff-my.sharepoint.com/), create an accessible sharing link and paste it at the end of the Summary and Conclusions section of the report.
- The PDF also links to a [SharePoint sharing guide](https://youtu.be/8uN1Ap6LAKk).

## Grading rubric

Each criterion is worth 10 points, for a total of 100. Each is scored at 100%, 75%, 50%, 25% or 0% of its points. Excellent means every descriptor element is present and independent, justified judgment is evident. Good means largely met with minor gaps. Satisfactory means essentials are present with limited depth or evidence. Insufficient means substantial elements are missing or unjustified. Missing means zero.

| Criterion | Points | Excellent performance |
|---|---:|---|
| Executive summary | 10 | One page maximum covering purpose, scope, key findings, conclusions and recommendations. |
| Consolidated architecture | 10 | One integrated design covering network, storage, platform, multi-cloud, DR, operations and governance. Justify decisions, discuss trade-offs and residual risks, explain divergence from the group blueprint and provide appropriate PoC screenshots. |
| Implementation and evidence | 10 | Demonstrations align with the scenario and expected elements. Claims trace to artifacts through the evidence map, with appropriate PoC screenshots. |
| Operations, governance and cost/FinOps maturity | 10 | Monitoring, alerting and incident readiness operate against SLOs. Guardrails and RBAC are enforced and demonstrated. Spend analysis, FinOps cadence, chargeback and egress guardrails form a credible operating practice. Include appropriate PoC screenshots. |
| Performance benchmarking | 10 | Sound baseline and stress/chaos experiment, results interpreted against SLOs, capacity headroom discussed, implementable regression-gate proposal and appropriate PoC screenshots. |
| Sustainability and future-proofing | 10 | Specific efficiency measures tied to SLO-balanced targets. Evolvability, logistics edge relevance and container hardening grounded in the design. Case-study lessons connect to choices. |
| Reflection video | 10 | Meets requirements and covers project overview, milestone progress and genuine reflection on learning. |
| Validation and referencing | 10 | Reputable sources support key positions at decision points. Complete, matching APA citations and references. |
| Use of AI | 10 | Accurate account of AI use, verification and learning, supported by appropriate screenshots. |
| Structure and presentation | 10 | Word count and chapter structure respected, professional language and diagrams, complete and accurate checklist and evidence map. |

## Submission checklist and evidence map

Complete the following table and place it after References. Fill in actual page numbers and inclusion status once the report is finalized. Do not invent evidence or page numbers.

| Item | Included (Yes/No) | Where (page) |
|---|---|---|
| Executive summary for the Nerdy Logistics board | | |
| Consolidated chapters in final state (architecture, network, storage/platform, multi-cloud/migration, DR, operations, automation, governance) | | |
| Trade-off and residual-risk discussion per chapter | | |
| Account of divergence from the group blueprint | | |
| Performance benchmarking, including PoC and regression-gate proposal | | |
| Cost governance and FinOps summary | | |
| Sustainability assessment | | |
| Future-proofing and advanced topics chapter | | |
| Reflection and professional development chapter | | |
| Reflective video link (max 3:00, picture-in-picture, SharePoint) | | |
| Section on use of AI (text and screenshots) | | |
| Reference list (APA style) | | |

## Guidance for AI-assisted work

- Treat the scenario and requirements above as the assignment baseline.
- Separate scenario requirements from proposed architecture decisions and from verified implementation results.
- When drafting, map each major decision to its rationale, reputable source, trade-offs, residual risks and available evidence.
- Use actual measurements, screenshots and resource identities for proof of concept. Mark missing evidence explicitly.
- Check the final report against the rubric and evidence map, the five-section structure, the word limit and the video requirements.

## Source page guide

| PDF pages | Content |
|---|---|
| 1 | Assessment overview, scenario and start of departments table |
| 2 | Departments table, submission format and start of expected elements |
| 3 | Expected elements and start of grading rubric |
| 4 | Grading rubric |
| 5 | Checklist and evidence map, reflective video instructions |
| 6 | SharePoint guide link and video requirements |
