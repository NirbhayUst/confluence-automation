---
id: REQ-90071d20
title: "Access Control Architecture"
source_type: local
source_id: "Access+Control+Architecture.docx"
source_location: "requirements/Access+Control+Architecture.docx"
source_hash: "2fbd5b212a01d9666726664013db2af507e725f40acb179e3d713e509cd3da5f"
area: "general"
template_version: "1.0"
generated_by: "rule-based-1"
status: published
---

# Access Control Architecture

> Source: `requirements/Access+Control+Architecture.docx` · Hash: `2fbd5b21`

## Summary

Generated without an LLM from 4 requirement section(s). Sections with no requirement statements were not turned into stories: Access Control Architecture, Executive Summary, Document Structure, Design Principles, System Overview, CertPay Current Architecture, Unified Access Flow, Feature and Permission Migration, Permission Categories, Access Code and Hierarchy Model, Root / Corporation, ISV-A branch, ISV-B branch, Assignment Rules, Permission Framework, Persona Mapping, Implementation Considerations, Recommended Option: Custom Fee Tier, Alternative Options, Security and Governance, Audit Requirements, Migration Approach, Migration Sequence, Migration Mapping Pattern, CertPay user, DPP user, Validation Checklist.

## User Stories

### US-90071d20-01: DPP Target Architecture

**As a** user, **I want** Migration implication: Every CertPay Admin Portal role and Reporting Portal checkbox must map to a DPP permission, permission variant, or permission bundle, **so that** the requirement "DPP Target Architecture" is met.

**Priority:** Must
**Source references:** DPP Target Architecture

**Acceptance Criteria**

- [ ] Given the requirement "DPP Target Architecture" applies, when it is exercised, then Migration implication: Every CertPay Admin Portal role and Reporting Portal checkbox must map to a DPP permission, permission variant, or permission bundle

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

---

### US-90071d20-02: Scoping Enforcement

**As a** user, **I want** Scope enforcement must occur at the data layer, not only in the user interface, **so that** the requirement "Scoping Enforcement" is met.

**Priority:** Must
**Source references:** Scoping Enforcement

**Acceptance Criteria**

- [ ] Given the requirement "Scoping Enforcement" applies, when it is exercised, then Scope enforcement must occur at the data layer, not only in the user interface

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

---

### US-90071d20-03: Customer Support — Agent Assist

**As a** user, **I want** Known gap: Agent Assist fee billing must be implemented through a supported workaround and validated with Finance and Settlement owners, **so that** the requirement "Customer Support — Agent Assist" is met.

**Priority:** Must
**Source references:** Customer Support — Agent Assist

**Acceptance Criteria**

- [ ] Given the requirement "Customer Support — Agent Assist" applies, when it is exercised, then Known gap: Agent Assist fee billing must be implemented through a supported workaround and validated with Finance and Settlement owners

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

---

### US-90071d20-04: Access Control Principles

**As a** user, **I want** Explicit permissions: Each capability must be assigned directly or through a documented bundle, **so that** the requirement "Access Control Principles" is met.

**Priority:** Must
**Source references:** Access Control Principles

**Acceptance Criteria**

- [ ] Given the requirement "Access Control Principles" applies, when it is exercised, then Explicit permissions: Each capability must be assigned directly or through a documented bundle

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

## Traceability

| Story ID | Source section | Priority |
|---|---|---|
| US-90071d20-01 | DPP Target Architecture | Must |
| US-90071d20-02 | Scoping Enforcement | Must |
| US-90071d20-03 | Customer Support — Agent Assist | Must |
| US-90071d20-04 | Access Control Principles | Must |
