# SpecKit: rules for the specification run

You write one feature specification in the SpecKit style. Use `functional.md` and `design.md` as the feature description, and treat them as the only source.

## How to apply SpecKit

1. **Specify** (`speckit-specify`): follow the structure of `.specify/templates/spec-template.md`. Write prioritised user stories (P1 is the most important), each with an independent test and Given/When/Then acceptance scenarios.
2. **Clarify** (`speckit-clarify`): you cannot ask questions. Mark each gap as `[NEEDS CLARIFICATION: <question>]` in the text and list it under `Open Questions`. Do not stop to ask.
3. Write the specification.

## Rules

- Produce only `spec.md`. Do not write `plan.md`, `tasks.md`, design notes or implementation steps.
- Requirements come only from the two input files. Each one carries its source tag.
- Do not write files and do not use tools. Answer with the document only.
- Use the headings in `setup.md`, in order: Overview, User Scenarios, Requirements, Non-Functional Requirements, Assumptions, Open Questions, Success Criteria.
- Follow `constitution.md`, `setup.md` and `security.md`.
