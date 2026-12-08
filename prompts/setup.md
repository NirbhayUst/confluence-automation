# Setup: output format and file rules

## Consolidation output (Grok)

Return exactly this structure, with the markers on their own lines and nothing before or after them:

```
<<<FILE functional.md>>>
(the full functional.md)
<<<FILE design.md>>>
(the full design.md)
<<<END>>>
```

## Files

| File | Written by | Purpose |
|---|---|---|
| `functional.md` | Grok | Consolidated functional content |
| `design.md` | Grok | Consolidated technical and design content |
| `spec.md` | Superpower and SpecKit | One specification per tool |

## Markdown standards

- UTF-8 text, ATX headings (`#`, `##`, `###`), one level-1 title per file.
- Level-2 headings are the sections listed below. Do not add a second level-2 section with the same name.
- Requirements are numbered (`FR-001`, `NFR-001`) so they can be referenced.
- Tables only where a list would be unclear. No HTML.
- Do not wrap the whole document in a code fence.

## Specification layout (spec.md)

A spec is accepted only when it has a level-1 title and these level-2 headings, in this order:

1. `## Overview`
2. `## User Scenarios`
3. `## Requirements`
4. `## Non-Functional Requirements`
5. `## Assumptions`
6. `## Open Questions`
7. `## Success Criteria`

Extra subsections (`###`) are allowed under any of them.

## Naming

- Folder per project: `brain/userstories/<area>/<project-slug>/`, where the slug comes from the Confluence root folder title.
- File names are fixed: `functional.md`, `design.md`, `Superpower/specs/spec.md`, `SpecKit/spec.md`.
