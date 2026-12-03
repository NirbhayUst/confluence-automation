# Requirements Document Comparison Plan

> Status: DRAFT, not yet approved by the owner. No documents are generated until approval.

**Goal:** Produce one detailed requirements Markdown document per LLM run from Confluence page 557057 ("Instant Refunds Decision Brief", personal space `~712020b75e441c6d7547789a941c5f376031d1`), so the outputs can be compared.

**Source URL:** https://ust-team-uj45gmza.atlassian.net/wiki/spaces/~712020b75e441c6d7547789a941c5f376031d1/pages/557057

## Output files

- `brain/userstories/general/superpowers/instant-refunds-decision-brief-requirements.md`
- `brain/userstories/general/claude/instant-refunds-decision-brief-requirements.md`
- `brain/userstories/general/speckit/instant-refunds-decision-brief-requirements.md`

## Template

Header (source title, page ID, source URL, generator, audience), then these sections in order:

1. Scope
2. Stakeholders
3. Business Rules
4. Functional Requirements (user stories "As a <role>, I want <capability>, so that <benefit>", each with acceptance criteria)
5. Validation Rules
6. Assumptions
7. Constraints
8. Dependencies
9. Exceptions
10. Out of Scope
11. Acceptance Criteria
12. Non-Functional Requirements (NFRs)
13. Success Metrics
14. Open Questions

## Rules for every document

- Each requirement cites the source section it comes from.
- Anything the source does not state is marked `[Assumption]`.
- Anything the source leaves UNDECIDED goes under Open Questions, not as a firm requirement.
- Restate the source as requirements; do not copy it verbatim.
- No personal data. Nothing is committed or published.

## Tasks

### Task 1: Superpowers run
Written in this session by the assistant (Haiku 5.5). Check it against the template and citation rule.

### Task 2: Claude run
A separate Sonnet subagent receives the source page and the template only. It does not see the other outputs. Check it against the same template and citation rule.

### Task 3: SpecKit run (blocked)
Blocked until the owner approves installing spec-kit (`specify`, via uv) on this machine.

### Task 4: Check
Each document is checked against the section list and the citation rule.

## Review points

- The source repeats its "Scope for v1" section; the output must not repeat it.
- The page title is "Instant Refunds Decision Brief", not "Context".

## Open decisions for the owner

1. Is Sonnet acceptable for the Claude run?
2. Is installing spec-kit approved for the SpecKit run?
3. What to do with the partial Claude-run file at `brain/userstories/general/claude/instant-refunds-decision-brief-requirements.md`: regenerate it or delete it?
