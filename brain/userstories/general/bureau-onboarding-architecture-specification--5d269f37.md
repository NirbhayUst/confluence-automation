---
id: REQ-5d269f37
title: "Bureau Onboarding Architecture & Specification"
source_type: local
source_id: "Bureau+Onboarding+Architecture+&+Specification.docx"
source_location: "requirements/Bureau+Onboarding+Architecture+&+Specification.docx"
source_hash: "bc56d5737c3f772b049061b46e1bbbc2bd048992a449e12d657016fd3766f46e"
area: "general"
template_version: "1.0"
generated_by: "rule-based-1"
status: published
---

# Bureau Onboarding Architecture & Specification

> Source: `requirements/Bureau+Onboarding+Architecture+&+Specification.docx` · Hash: `bc56d573`

## Summary

Generated without an LLM from 3 requirement section(s). Sections with no requirement statements were not turned into stories: Bureau Onboarding Architecture & Specification, Executive summary, 1.1 CertPay onboarding model, 1.2 Target DPP hierarchy, Target DPP architecture, Prerequisite:, Entity and configuration model, Merchant entity, MerchantConfigType and MID mapping, Data Migration workflow: existing CertPay bureau, Database model and migration changes, CoreMerchant extensions, Multi-MID, Fee configuration, Provisioning procedures, Runtime payment and settlement behavior, Supported channels, Migration validation checklist, Key decisions and non-goals.

## User Stories

### US-5d269f37-01: CertPay and DPP operating models

**As a** user, **I want** MID structure | Primary MID plus fee-related MIDs | Single MID mapped to one DDA | MerchantConfigType for MID mapping; use ParentMerNo when a child fee MID must reference the primary bureau MID, **so that** the requirement "CertPay and DPP operating models" is met.

**Priority:** Must
**Source references:** CertPay and DPP operating models

**Acceptance Criteria**

- [ ] Given the requirement "CertPay and DPP operating models" applies, when it is exercised, then MID structure | Primary MID plus fee-related MIDs | Single MID mapped to one DDA | MerchantConfigType for MID mapping; use ParentMerNo when a child fee MID must reference the primary bureau MID

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

---

### US-5d269f37-02: Extended channel configuration

**As a** user, **I want** Production implementation should also enforce referential integrity for ParentMerNo, validate BureauCode format and uniqueness, and protect sensitive account and credential data through approved security controls, **so that** the requirement "Extended channel configuration" is met.

**Priority:** Should
**Source references:** Extended channel configuration

**Acceptance Criteria**

- [ ] Given the requirement "Extended channel configuration" applies, when it is exercised, then Production implementation should also enforce referential integrity for ParentMerNo, validate BureauCode format and uniqueness, and protect sensitive account and credential data through approved security controls

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

---

### US-5d269f37-03: Security and identity provisioning

**As a** user, **I want** Legacy CertPay LoginId and TransactionKey credentials must not be carried forward as the primary DPP authentication mechanism, **so that** the requirement "Security and identity provisioning" is met.

**Priority:** Must
**Source references:** Security and identity provisioning

**Acceptance Criteria**

- [ ] Given the requirement "Security and identity provisioning" applies, when it is exercised, then Legacy CertPay LoginId and TransactionKey credentials must not be carried forward as the primary DPP authentication mechanism

**Assumptions**

- Role defaulted to 'user'; the source does not name one.
- Benefit is not stated in the source; the default is that the requirement is met.

**Open Questions**

- Who is the user role for this requirement?

## Traceability

| Story ID | Source section | Priority |
|---|---|---|
| US-5d269f37-01 | CertPay and DPP operating models | Must |
| US-5d269f37-02 | Extended channel configuration | Should |
| US-5d269f37-03 | Security and identity provisioning | Must |
