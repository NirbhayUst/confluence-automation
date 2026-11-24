# SPEC: Requirement Documents → User Stories → Markdown → GitHub "Brain" Repository

| Field | Value |
|---|---|
| Document | Specification for Spec-Driven Development (SDD) |
| Version | 0.9 (Approved for Phase 2) |
| Date | 2026-11-19 |
| Owner | Vivekanand (UST) |
| Status | v0.9 approved by the owner on 2026-11-20 for Phase 2 scope (live Confluence, Groq summaries, automated runs). Open items in Section 15 |

---

## 1. Purpose

Build a web application that reads requirement documents, produces structured **User Stories** (with acceptance criteria) from them, and publishes the result as **Markdown (`.md`) files** to a **`brain/` folder at the root of this repository**, which acts as the team's knowledge base.

The process is automatic: the application takes the documents, produces summaries in User Story format, and creates the Markdown files. The files go either to a local output folder or to `brain/` in this repository. When publishing to `brain/`, the application creates one branch from `main` and one pull request per source document; a reviewer merges each pull request in GitHub. The application never merges and performs no review step itself.

Phase 1 reads documents from the local machine. Phase 2 (v0.9) adds **Confluence** as a live source. The application connects to a **Confluence MCP server** as an MCP client, lists the pages in allow-listed spaces, and reads their content. Summaries are produced by a **free LLM** only. In v0.9 the output is a summary (summary, key points, open questions) and no user stories are generated (A24). The whole run can be **automated** on a schedule. The core pipeline is otherwise unchanged, and every publication still goes through a pull request that a human merges.

## 2. Goals

### 2.1 Goals
- G1. Ingest requirement documents from a local folder (Phase 1) and Confluence (Phase 2).
- G2. Convert each requirement document into one or more User Stories in a consistent format.
- G3. Write the generated stories as `.md` files to a local output folder, or open one pull request per document that adds them under `brain/` (branch from `main`).
- G4. Keep the source-to-output link so re-running the pipeline updates files instead of duplicating them.
- G5. Be built so the source connector (local / Confluence) is swappable.
- G6. (v0.9) Read live Confluence pages through a Confluence MCP connector and summarise them into User Stories with a free LLM. The rule-based generator stays in the code but is not used.
- G7. (v0.9) Run the whole process unattended on a schedule. A person still reviews and merges each pull request.

## 3. Glossary

| Term | Meaning |
|---|---|
| Requirement Document (RD) | Source document describing business or functional requirements (DOCX, PDF, MD, TXT, HTML in v1; Confluence page, live from v0.9) |
| Source Item | A normalized representation of one RD, regardless of origin |
| User Story | A statement in the form "As a <role>, I want <capability>, so that <benefit>" with acceptance criteria |
| Story Set | All User Stories generated from one Source Item |
| Brain | The `brain/` folder at the root of this repository that stores the published Markdown |
| Job | One execution of the pipeline for a selected set of Source Items |
| Output Folder | The local folder where generated Markdown is written when the job's destination is `local` |
| Publication | Writing Markdown to the job's destination: a local output folder, or a pull request under `brain/` |

## 4. System Overview

```
 ┌──────────────┐   ┌───────────────────┐
 │ Local Folder │   │ Confluence (MCP)  │   Phase 2
 │  (Phase 1)   │   │                   │
 └──────┬───────┘   └────────┬──────────┘
        └──────────┬─────────┘
                   ▼
        ┌──────────────────────┐
        │ Source Connector API │  (IRequirementSource)
        └──────────┬───────────┘
                   ▼
        ┌──────────────────────┐
        │ Parser / Normalizer  │  → Source Item (text + structure)
        └──────────┬───────────┘
                   ▼
        ┌──────────────────────┐
        │ Story Generator (LLM)│  → Story Set (JSON, schema-validated)
        └──────────┬───────────┘
                   ▼
        ┌──────────────────────┐
        │ Markdown Renderer    │  → .md files
        └──────────┬───────────┘
                   ▼
        ┌──────────────────────┐
        │ Output Writer        │  → local folder, or one PR per document into `brain/`
        └──────────────────────┘
```

## 5. Functional Requirements

Priority: **M** = Must, **S** = Should, **C** = Could.

### 5.1 Source Management

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-SRC-01 | M | The system shall let the user register a **local folder** as a source, only inside the allowed root folders (v1: `brain/requirements/` of this repository). | Given a valid absolute path, the folder is saved and listed. An invalid or non-existent path returns a validation error. |
| FR-SRC-02 | M | The system shall list all supported files in a registered source (recursively, configurable). | Listing shows file name, relative path, size, last-modified date, and type. Unsupported files are listed as "skipped" with reason. |
| FR-SRC-03 | M | The system shall support file types: `.docx`, `.pdf`, `.md`, `.txt`, `.html`. | Each type produces a Source Item with extracted text. Unsupported types are skipped with a reason. |
| FR-SRC-04 | S | The system shall let the user select individual documents (or a folder) to process. | Only selected items are sent to the generator. |
| FR-SRC-05 | M | (v0.9) The system shall read **Confluence** pages live through a **Confluence MCP connector**. The application is an MCP client: it connects to the configured MCP server, lists the pages in the configured spaces, and fetches page content. | Given a configured server and an allow-listed space, a job lists its pages and fetches the selected ones. A connection failure or a missing tool is reported with a clear message and fails only that job. Tested against a fake MCP server in CI and against the real server in a manual smoke test. |
| FR-SRC-06 | M | The source layer shall be implemented behind an interface (`IRequirementSource`) with `ListItemsAsync` and `GetItemAsync`. | Adding a Confluence connector requires no changes to parser, generator, renderer, or publisher code. |
| FR-SRC-07 | M | (v0.9) Confluence spaces are an allow-list in settings, the same rule as FR-SRC-01 (see A19). A space not on the list is rejected. | A fetch or list request for a space not on the list returns a validation error. |
| FR-SRC-08 | M | (v0.9) The MCP connection uses the transport the owner configures: **stdio** (a local server process) or **streamable HTTP** (a remote server). | Both transports pass the same contract tests against the fake server. |
| FR-SRC-09 | M | (v0.9) The MCP tool names (list pages, get page) and the connection settings are configuration, not code. A different server needs no code change. | Changing the tool names in settings changes the calls without a rebuild. |
| FR-SRC-10 | M | (v0.9) A user can give a Confluence page by its full URL, and the system summarises that page through the MCP connector. The page's space must be on the allow-list (FR-SRC-07), and that check happens before the page is read. Bare page IDs and short links are not accepted. | A full URL for a page in an allowed space produces a summary file. A URL for any other space is rejected with no MCP call. |

### 5.2 Parsing and Normalization

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-PRS-01 | M | Each document is converted to a **Source Item** with: `SourceId`, `Title`, `SourceType`, `SourceLocation`, `ContentHash` (SHA-256), `PlainText`, `Sections[]` (heading + text), `ExtractedAt`. | Fields are populated for all supported types. |
| FR-PRS-02 | M | Headings, lists, and tables are preserved in `Sections[]` where present. | A DOCX with Heading 1/2 produces matching sections. |
| FR-PRS-03 | M | Documents larger than the LLM context budget are split into chunks at section boundaries. | No chunk exceeds the configured token budget (default 60,000 characters); no section is split mid-sentence. |
| FR-PRS-04 | S | Images and embedded objects are ignored, with a note recorded in the Source Item. | Output contains an "images omitted" warning count. |
| FR-PRS-05 | M | Parsing failures are recorded per document and do not stop the job. | Job report lists failed documents with error message. |

### 5.3 Sensitive Data Check

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-SEC-01 | M | Before any text is sent to the LLM, the system shall scan for sensitive identifiers (SSN, Aadhaar, PAN, passport numbers, driver's licence numbers, credit card numbers, patient record markers). | A detected match blocks the document from generation and marks it "Blocked — sensitive data detected" with location (section, line) but **does not display or store the matched value**. |
| FR-SEC-02 | M | The user may override a block only by removing the content from the source document and re-running. No override in v1. | Override option does not exist in UI or API. |
| FR-SEC-03 | M | (v0.9) Page text sent to a **cloud** LLM provider leaves the company network. The owner chose Groq, a cloud provider, on 2026-11-20. Compliance confirmation is open (A20), and the settings-screen warning is not built yet. | With default settings, no text goes to a cloud provider. Enabling one requires the setting, and the warning is shown. |

> Note: the detector must mask matched values in all logs, UI, and API responses (only type and location are shown).

### 5.4 User Story Generation

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-GEN-01 | M | (v0.9) The system shall generate a **summary** per Source Item with a free LLM (FR-GEN-08): a summary, key points, and open questions. No user stories are generated in v0.9 (A24). There is no per-job choice of generator, because choosing per run is manual work. | Generation runs asynchronously; progress is visible in the UI. |
| FR-GEN-02 | M | (Story output; not used in v0.9, see A24.) Each story shall contain: `Id` (e.g., `US-<SourceShortId>-<nn>`), `Title`, `Role`, `Capability`, `Benefit`, `AcceptanceCriteria[]` (Given/When/Then), `Priority` (MoSCoW), `Assumptions[]`, `OpenQuestions[]`, `SourceReferences[]` (section names). | All fields present; `AcceptanceCriteria` has at least one item per story. |
| FR-GEN-03 | M | Generator output shall be **structured JSON** validated against a JSON Schema. Invalid output triggers one automatic retry with the validation errors appended, then is marked "Failed". | No invalid JSON is rendered or published. |
| FR-GEN-04 | M | The generator shall not invent requirements. Content not supported by the source shall be placed in `OpenQuestions[]` instead of `AcceptanceCriteria[]`. | Prompt contains this rule; test fixtures verify it. |
| FR-GEN-05 | S | The user can select a prompt template and a target story granularity (e.g., "one story per requirement" or "one per feature"). Default: one story per requirement heading. | Template and granularity are stored with the Job. |
| FR-GEN-06 | S | The generator records token usage and estimated cost per Job. | Job detail shows input/output tokens. |
| FR-GEN-07 | M | Generation is idempotent per (SourceId, ContentHash, TemplateVersion, Granularity, Model): re-running with unchanged input returns the existing Story Set unless the user forces regeneration. | Cache hit is visible in the job log. |
| FR-GEN-08 | M | (v0.9) The `llm` generator uses a free model. Provider: **Groq** (cloud, free tier), by owner decision of 2026-11-20. It replaces the local Ollama model; page text leaves the company network (A20). Provider and model are settings (A3). | Each provider sits behind one interface; switching provider needs no pipeline change. A cloud provider is used only when the setting names it. Output passes the same schema validation as FR-GEN-03. |
| FR-GEN-09 | M | (v0.9) The rule-based generator stays in the code, unchanged, but is not registered or called by any job. Retiring it is a later decision. | Its existing tests pass with no edits. |
| FR-GEN-10 | M | (v0.9) The summary contains only what the source states. Key points and open questions come from the document, and anything unsupported goes to open questions. Output is schema-validated (FR-GEN-03) and idempotent (FR-GEN-07). | The prompt states the rule. The schema rejects story fields. A repeated run with unchanged input returns the cached summary. |

### 5.5 Markdown Rendering and Output

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-MD-01 | M | Each Source Item produces one Markdown file containing its Story Set or summary, using the template in Section 7.4 (stories) or 7.5 (summary, v0.9). | File renders correctly on GitHub (checked by preview). |
| FR-MD-02 | M | Each file begins with YAML front matter (Section 7.2). | Front matter parses as valid YAML. |
| FR-MD-03 | M | File names are deterministic: `brain/userstories/<area>/<slug-of-title>--<shortHash>.md` (see 7.1 and 7.3). | Same input always produces the same path. |
| FR-MD-04 | M | Rendering is deterministic: same input → byte-identical output. | Unit test compares output with golden file. |
| FR-MD-05 | S | An index file `README.md` (or `index.md`) per area lists all stories with links. | Index regenerates on every publication. |
| FR-OUT-01 | M | The system shall write each rendered Markdown file to a configured **local output folder**. The default local output folder is the `brain/` folder at the root of this repository. | Files are written at the paths in 7.3 under the folder. The folder is checked (exists and is writable) when saved in Settings. |
| FR-OUT-02 | M | Each Job has one destination: `local` (the output folder) or `brain` (commit to `main` under `brain/`, per FR-GH-02). The destination is chosen when the Job is created and defaults to `local`. | Destination is stored with the Job. `brain` is not offered if the GitHub connection test fails. |
| FR-OUT-03 | M | Local writes are atomic per Job: files are written to a temporary folder and moved into place only when all files succeed. | Simulated write failure leaves the output folder unchanged. |
| FR-OUT-04 | M | Writing a file whose content is unchanged is a no-op. | Re-running an unchanged source does not modify its file. |

### 5.6 GitHub Publication (Brain Repository)

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-GH-01 | M | The system shall publish to the configured GitHub repository (default: this repository, under `brain/`) using a GitHub App or fine-grained PAT stored in secure configuration. | Connection test endpoint returns repo name and default branch. |
| FR-GH-02 | M | When the Job's destination is `brain`, publication runs automatically at the end of the Job. For **each source document** read from `brain/requirements/`, it creates a branch from `main` (`sdd/<job-id>/<short-source-id>`), commits that document's Markdown files under `brain/userstories/` on that branch, and opens a **pull request** into `main`. Each requirement document therefore has its own branch and PR, which can be reviewed separately. | PR URL per document is stored and shown in the UI. |
| FR-GH-03 | M | Publication to `brain` always goes through a pull request. The application never merges it, and no setting allows a direct commit to `main`. (Owner decision, v0.8: this replaces the v0.7 direct-commit mode.) | No code path or setting writes to the default branch of this repository. |
| FR-GH-04 | M | Commit message format: `docs(stories): <n> stories from <m> requirement docs [job <id>]`. | Verified in test. |
| FR-GH-05 | M | Publication is atomic per source document: all of a document's files go into one commit on its branch, or none do. A failure on one document does not stop the others, and its branch is removed. | Simulated API failure leaves no partial commit and no orphan branch. |
| FR-GH-06 | M | If a file already exists at the same path, it is updated (not duplicated). | Re-publishing an unchanged source produces no commit. |
| FR-GH-07 | M | Commit author is the configured service identity (see A15). The PR body lists the source document, its hash, and the job ID. | PR body contains the source document, its hash, and the job ID. |

### 5.7 Traceability and Change Detection

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-TRC-01 | M | Each published file records `source_id`, `source_location`, `source_hash` in front matter. `job_id` and `published_at` are recorded in the commit message and the Publication record, not in the file (so unchanged input yields an identical file). | Fields present and correct; re-running an unchanged source leaves the file byte-identical. |
| FR-TRC-02 | M | On re-run, the system compares `ContentHash` of each source with the last published hash and flags items as **New**, **Changed**, **Unchanged**, or **Removed**. | Status shown in source list. |
| FR-TRC-03 | S | "Removed" sources produce a deprecation note in the existing Markdown; files are not deleted automatically. | No file deletion occurs in v1. |

### 5.7a Automated Runs (v0.9)

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-AUT-01 | M | A **schedule** per source runs a Job at a set interval (for example, daily) without user action. "Run now" stays available. Schedules are off by default. | A schedule fires a Job, and the Job records its trigger as `schedule` or `manual`. |
| FR-AUT-02 | M | A scheduled run uses the same pipeline and destination rules as a manual run. For destination `brain`, it still opens one PR per document and never merges (FR-GH-03). | A scheduled run with a changed page opens a PR. No code path merges it. |
| FR-AUT-03 | M | A run finds the pages whose ContentHash changed (FR-TRC-02). Unchanged pages cause no LLM call and no commit. | Re-running with no changes makes zero LLM calls and opens no PR. |
| FR-AUT-04 | M | Each automated run records start, end, trigger, and the outcome per page. One failed page does not stop the others (FR-PRS-05). | The Job report shows the per-page outcome. |

### 5.8 Jobs, Logs, and Settings

| ID | Pri | Requirement | Acceptance Criteria |
|---|---|---|---|
| FR-JOB-01 | M | Every run is recorded as a Job with status: `Queued → Parsing → Generating → Publishing → Published` or `Failed` / `Cancelled`. `Published` means the files were written to the local output folder, or the pull request was opened. | Status transitions are persisted. |
| FR-JOB-02 | M | Job detail shows per-document result, errors, token usage, and PR link. | Visible in UI and via API. |
| FR-JOB-03 | S | Jobs can be cancelled while Queued or Generating. | Cancelled jobs do not publish. |
| FR-CFG-01 | M | Settings screen manages: source paths, local output folder, GitHub repo/branch, LLM model, token budget, template version. | Changes are validated and audited. |
| FR-CFG-02 | M | Secrets (GitHub token, LLM provider API keys, Confluence MCP token) are stored in environment variables or a secret store, never in source control or the browser. | Secrets absent from `appsettings.json` in repo. |

## 6. Non-Functional Requirements

| ID | Category | Requirement |
|---|---|---|
| NFR-01 | Performance | Parsing a 50-page DOCX shall complete in under 10 seconds. |
| NFR-02 | Performance | UI pages load in under 2 seconds on the internal network (initial load, cached assets). |
| NFR-03 | Reliability | LLM and GitHub calls use retry with exponential backoff (max 3 attempts) and respect rate-limit headers. |
| NFR-04 | Reliability | Jobs survive an application restart: in-flight jobs resume or are marked Failed with reason. |
| NFR-05 | Security | All sensitive-data handling follows FR-SEC-01. No PII is written to logs. |
| NFR-06 | Security | HTTPS only; CORS restricted to the Angular origin; anti-forgery on state-changing calls. |
| NFR-07 | Security | Dependencies scanned for vulnerabilities in CI (`dotnet list package --vulnerable`, `npm audit`). |
| NFR-08 | Observability | Structured logs (JSON) with `JobId` and `SourceId` correlation; health endpoint at `/health`. |
| NFR-09 | Auditability | Every job run and every publication records timestamp and job ID. Recording a service identity is deferred (A15). |
| NFR-10 | Maintainability | Backend follows layered architecture (Section 8); unit test coverage ≥ 80% on Application and Domain layers. |
| NFR-11 | Accessibility | Angular UI meets WCAG 2.1 AA for keyboard navigation and contrast. |
| NFR-12 | Portability | Runs on Windows and Linux; Docker image optional. |
| NFR-13 | Data retention | Source text and generated JSON retained for 90 days (configurable); Markdown is retained in Git. |

## 7. Output Format Specification

### 7.1 File Layout in `brain`

```
brain/
├── userstories/
│   ├── <area-slug>/
│   │   ├── README.md                          ← index of stories in this area
│   │   └── <title-slug>--<shortHash>.md       ← one file per Source Item
└── CHANGELOG.md                               ← one line per publication (optional, FR-MD-05)
```

### 7.2 YAML Front Matter

```yaml
---
id: REQ-<shortHash>
title: "<Source document title>"
source_type: local | confluence
source_id: "<stable id: relative path or Confluence page ID>"
source_location: "<path or URL>"
source_hash: "<sha256>"
area: "<area-slug>"
template_version: "1.0"
generated_by: "<model name>"
status: published | deprecated
---
```

### 7.3 File Naming

- `area-slug`: lowercase, hyphen-separated, from the `area` setting. The first folder of the source path is not used.
- `title-slug`: lowercase ASCII, max 60 characters, non-alphanumerics replaced by `-`.
- `shortHash`: first 8 characters of the SHA-256 of `source_id`, so renaming the title does not change the path.

### 7.4 Document Body Template

```markdown
# <Source document title>

> Source: `<source_location>` · Hash: `<short source_hash>`

## Summary

<2–5 sentence summary of the source document.>

## User Stories

### US-<shortHash>-01: <Story title>

**As a** <role>, **I want** <capability>, **so that** <benefit>.

**Priority:** Must | Should | Could
**Source references:** <section names>

**Acceptance Criteria**

- [ ] Given <context>, when <action>, then <outcome>
- [ ] Given ..., when ..., then ...

**Assumptions**

- <assumption>

**Open Questions**

- <question>

---

### US-<shortHash>-02: ...

## Traceability

| Story ID | Source section | Priority |
|---|---|---|
| US-<shortHash>-01 | 3.2 Login | Must |
```

### 7.5 Summary Document Template (v0.9)

Used when the output is a summary (A24). The front matter is the same as 7.2.

```markdown
# <Source document title>

> Source: `<source_location>` · Hash: `<short source_hash>`

## Summary

<2–5 sentences, only what the source states.>

## Key Points

- <point>

## Open Questions

- <question, or "None">
```

## 8. Architecture

### 8.1 Technology Stack

| Layer | Choice | Notes |
|---|---|---|
| Backend (API) | ASP.NET Core Web API on .NET 10 (LTS) | C# 14, nullable reference types and implicit usings enabled |
| Frontend (UI) | Angular 20, standalone components, TypeScript 5.8 in strict mode | Angular Material to be added in M3; signals for state |
| Testing (backend) | xUnit v3 | Unit, contract, and integration tests |
| Persistence | SQLite via EF Core (switchable to SQL Server) | Stores sources, jobs, story sets, audit log |
| DOCX parsing | DocumentFormat.OpenXml | |
| PDF parsing | PdfPig (or PDFsharp) for text extraction | Scanned PDFs (OCR) out of scope v1 |
| HTML parsing | AngleSharp | |
| LLM (rule-based is the default generator) | Groq chat API (cloud, free tier; owner decision 2026-11-20) via typed HttpClient | Provider and model ID configurable (FR-GEN-08) |
| MCP client | Official MCP C# SDK or a minimal JSON-RPC client; stdio and streamable HTTP transports | Used only for Confluence (FR-SRC-05 to 09) |
| GitHub | Octokit.net, GitHub App or fine-grained PAT | |
| JSON Schema | JsonSchema.Net | For generator output validation |
| Testing | xUnit, FluentAssertions, Playwright (Angular E2E), Testcontainers optional | |
| Logging | Serilog with JSON sink | |

### 8.2 Backend Solution Layout

```
RequirementStories.sln
├── src/
│   ├── RequirementStories.Api            ← ASP.NET Core, controllers, DI, middleware
│   ├── RequirementStories.Application    ← use cases, DTOs, interfaces, orchestration
│   ├── RequirementStories.Domain         ← entities, value objects, enums, rules
│   ├── RequirementStories.Infrastructure ← EF Core, file system, LLM, GitHub, MCP clients
│   └── RequirementStories.Parsing        ← DOCX/PDF/HTML/MD/TXT parsers
└── tests/
    ├── RequirementStories.UnitTests
    ├── RequirementStories.IntegrationTests
    └── RequirementStories.ContractTests
```

### 8.3 Frontend Layout

```
web/
├── src/app/
│   ├── core/            ← ApiService (typed client for /api/v1)
│   ├── features/
│   │   ├── sources/     ← source list (FR-SRC-01/02)
│   │   ├── jobs/        ← job list with status and PR link (FR-JOB-01/02)
│   │   ├── publish/     ← publication history and PR links (FR-GH-*)
│   │   └── settings/    ← configuration form (FR-CFG-01)
│   └── shared/          ← shared components and models (planned)
└── e2e/                 ← Playwright tests (planned, M5)
```

### 8.4 Key Interfaces

```csharp
public interface IRequirementSource
{
    string Kind { get; }                                    // "local" | "confluence"
    Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct);
    Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct);
}

public interface IStoryGenerator
{
    Task<StorySet> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct);
}

public interface IMarkdownRenderer
{
    RenderedFile Render(StorySet set, PublicationContext context);
}

public interface IBrainPublisher
{
    Task<PublicationResult> PublishAsync(IReadOnlyList<RenderedFile> files, PublishOptions options, CancellationToken ct);
}

public interface ISensitiveDataScanner
{
    ScanResult Scan(string text);   // returns types and locations only, never matched values
}
```

### 8.5 Confluence MCP Integration (v0.9, live)

- The application is an **MCP client**. It opens one connection to the configured Confluence MCP server, over stdio or streamable HTTP (FR-SRC-08).
- `ConfluenceMcpSource : IRequirementSource` calls the server's list and get tools (names configured, FR-SRC-09) to list pages in allow-listed spaces and fetch page content.
- The connector always fetches the Confluence storage format (`convert_to_markdown` false). It is used for the content hash and for `Sections[]`, built with the HTML normalizer.
- Routing (owner, 2026-11-20; A26): if the storage text is 20,000 characters or fewer, the LLM reads the storage text as it is, macros included. If it is longer, the connector fetches the Markdown version (`convert_to_markdown` true) and the LLM reads that instead. Nothing is removed or checked first, so macro content is not skipped (A21 closed).
- The sensitive scan (FR-SEC-01) runs on the text the LLM would read. A blocked page is never sent to the LLM. Redaction is not used.
- `SourceId` = Confluence page ID; `SourceLocation` = page URL; `ContentHash` = hash of the body, not of the page metadata.
- Server command or URL, transport, tool names, and allowed spaces are configuration. Credentials come only from environment variables (FR-CFG-02).
- `IMcpClient` (`ListPagesAsync`, `GetPageAsync`) stays as the seam. CI runs against a fake MCP server; the real server is used only in a manual smoke test.
- Attachments on Confluence pages are out of scope.

### 8.5a LLM Generators (v0.9)

- The pipeline has one generator: `SummaryGenerator`, which calls `ILlmClient` and validates the output against the summary schema (FR-GEN-10). `StoryGenerator` and `RuleBasedStoryGenerator` stay in the code, unchanged, and are not registered (FR-GEN-09, A24).
- `StoryGenerator` calls a provider through one interface (`ILlmClient`). Provider in v0.9: Groq (cloud, free tier; owner decision 2026-11-20). It replaces the local Ollama model. The API key is `GROQ_API_KEY`, read from the environment only.
- Endpoint and model: the `LlmBaseUrl` setting (default `https://api.groq.com/openai/v1`, https only) and the `LlmModel` setting (default `openai/gpt-oss-120b`). `llama-3.3-70b-versatile` is retiring for free and developer keys, so it is not the default. Both are settings values; the owner confirms the model id in the console before the first run (A3).
- Free-tier limits are a constraint: they cap requests per minute and per day, and providers change them without notice. A throttled call waits and retries (NFR-03); if the daily cap is hit, the affected items fail with a reason and the owner can rerun them.

### 8.6 Project Dependency Rules

Dependency direction between backend projects is enforced by project references, not by convention:

| Project | May reference | Must not reference |
|---|---|---|
| Domain | nothing | any other project |
| Application | Domain | Infrastructure, Parsing, Api |
| Parsing | Application | Infrastructure, Api |
| Infrastructure | Application | Parsing, Api |
| Api | Application, Infrastructure, Parsing | — |
| UnitTests | Domain, Application | — |

### 8.7 Technical Conventions

- **API:** URL-versioned under `/api/v1`; controllers use attribute routing; errors are RFC 7807 problem details; `/health` is the only unversioned endpoint.
- **Backend C#:** nullable reference types enabled; records for immutable DTOs and entities; async methods take a `CancellationToken`; business rules live in Domain (for example, `JobStatusTransitions`).
- **Angular:** standalone components only (no NgModules); built-in control flow (`@if`, `@for`); a single typed `ApiService` for all HTTP calls; `strict` and `strictTemplates` enabled.
- **Cross-cutting:** every new public behaviour carries a traceability tag to its FR/NFR ID (for example, `// FR-JOB-01`), which supports the traceability check in Section 17.

## 9. Pipeline Behaviour

```
Select sources
   │
   ▼
Create Job (Queued)
   │
   ▼
For each item (bounded parallelism, default 2):
   Parse ──► Sensitive scan ──► [blocked?] ──► record and skip
                    │
                    ▼
               Generate (rule-based or LLM, schema-validated, retry once)
                    │
                    ▼
               Persist Story Set
   │
   ▼
Render Markdown for all generated Story Sets
   │
   ▼
Write output: local folder, or one branch and PR per source document under `brain/`
   │
   ▼
Job = Published
```

## 10. Data Model (Summary)

Schedules are configuration in v0.9; persisting them is deferred (FR-AUT-01).

| Entity | Key Fields |
|---|---|
| `Source` | Id, Kind, Name, Root (path or space key), IsEnabled, CreatedAt |
| `SourceItem` | Id, SourceId, ExternalId, Title, SourceType, Location, ContentHash, PlainText, ExtractedAt |
| `Job` | Id, Status, Destination (local / brain), Trigger (manual / schedule), Generator (rule-based / llm), CreatedBy, CreatedAt, FinishedAt, TemplateVersion, Granularity, Model, TokensIn, TokensOut |
| `Schedule` | Id, SourceId, IntervalHours, Destination, Generator, Model, IsEnabled, LastRunAt, NextRunAt |
| `JobItem` | Id, JobId, SourceItemId, Result (Generated/Blocked/Failed/Cached), ErrorMessage |
| `StorySet` | Id, SourceItemId, JobId, Status (Generated/Published/Failed), Summary, CreatedAt |
| `UserStory` | Id, StorySetId, Order, Title, Role, Capability, Benefit, Priority, AcceptanceCriteria (JSON), Assumptions (JSON), OpenQuestions (JSON), SourceRefs (JSON) |
| `Publication` | Id, JobId, SourceItemId, Branch, CommitSha, PullRequestUrl, PublishedAt (job ID and publish time are kept here, not in the file) |
| `PublishedFile` | Path, SourceItemId, LastHash, LastPublicationId |
| `AuditEvent` | Id, Actor, Action, EntityType, EntityId, Timestamp, Details (no sensitive values) |

## 11. API Contract (Summary)

Base path: `/api/v1`

| Method | Path | Purpose |
|---|---|---|
| GET | `/sources` | List configured sources |
| POST | `/summaries` | (v0.9) Summarise one Confluence page given its full URL (FR-SRC-10) |
| POST | `/sources` | Register a source (local path) |
| GET | `/sources/{id}/items` | List documents with change status (New/Changed/Unchanged/Removed) |
| POST | `/jobs` | Create a job for selected item IDs (body: `{ itemIds[], forceRegenerate, granularity, templateVersion, destination }`); the job runs to publication or local write |
| GET | `/jobs` | List jobs |
| GET | `/jobs/{id}` | Job detail including per-item results and PR links |
| POST | `/jobs/{id}/cancel` | Cancel job |
| GET | `/storysets/{id}` | Get story set |
| GET | `/storysets/{id}/markdown` | Rendered Markdown for the story set |
| GET | `/settings` | Read settings (secrets masked) |
| PUT | `/settings` | Update settings |
| GET | `/health` | Health check |

Errors follow RFC 7807 (`application/problem+json`). Error responses never include matched sensitive values.

## 12. Security and Compliance

1. **Sensitive data**: FR-SEC-01 applies to every text path, including logs, exceptions, prompts, and stored LLM outputs.
2. **Secrets**: GitHub credentials, LLM provider keys, and the Confluence MCP token come from environment variables or a secret manager. Never committed.
3. **Least privilege**: GitHub token limited to `contents: write` and `pull_requests: write` on this repository only.
4. **Data sent to the LLM**: only the text of selected documents plus the prompt. No credentials, no user profile data.
5. **Input safety**: documents are untrusted. Parsers enforce size limits (default 25 MB per file) and do not execute macros or embedded content.
6. **Prompt injection**: the generator prompt treats document content as data; output is schema-validated and never executed.
7. **Audit**: every job run and publication is audited (NFR-09).

## 13. Testing Strategy

| Level | Scope | Examples |
|---|---|---|
| Unit | Parsers, scanner, renderer, slugging, hashing, change detection | Golden-file tests for Markdown; scanner tests with fake SSN/PAN patterns |
| Contract | `IRequirementSource`, LLM output schema, GitHub client | Recorded fixtures; schema accept/reject cases |
| Integration | API + EF Core + file system; publisher against a fake GitHub | Full job from folder to "Published" with fake GitHub |
| E2E | Angular + API | Register folder → generate → publish (mock LLM and fake GitHub) |
| Non-functional | Performance (NFR-01), restart resilience (NFR-04) | Timed parse of 50-page DOCX |

LLM calls are replaced by a deterministic fake in CI. A small set of live LLM tests runs manually.

**Acceptance fixtures**: keep a folder of 5–10 sample requirement documents (synthetic, no real customer data) with expected story counts and required sections.

## 14. Delivery Plan

| Milestone | Scope | Exit Criteria |
|---|---|---|
| M1 — Foundation | Solution skeleton, Angular shell, health check, settings, local folder source listing | Lists files from a folder in the UI |
| M2 — Parsing | DOCX, PDF, MD, TXT, HTML parsers; sensitive scanner; Source Items | Golden tests pass for all types |
| M3 — Generation | Prompt template, schema validation, retry, Story Set persistence, job status | Story Sets generated from samples with schema-valid output |
| M4 — Publish | Markdown renderer, local output writer, GitHub publisher (branch and PR per document under `brain/`), change detection | Sample set appears as one PR per document under `brain/` |
| M5 — Hardening | Retries, restart resilience, logging, security checks, docs | NFRs verified |
| M6 — Confluence live (v0.9) | `ConfluenceMcpSource` through a live MCP connection, with allow-listed spaces | Same job runs from a Confluence space with no pipeline changes; manual smoke test passes against the real server |
| M7 — Free LLM and automation (v0.9) | `SummaryGenerator` with Groq (owner decision 2026-11-20; Ollama removed); scheduled runs (FR-AUT) | Confluence space summarised unattended into one PR per changed page; the rule-based tests pass unedited, and the LLM is the only generator used by jobs |

## 15. Assumptions and Open Questions

| # | Item | Assumed default | Needs decision from |
|---|---|---|---|
| A1 | Target `brain/` folder structure and area names | `brain/userstories/<area>/`; area names come from a setting (owner, v0.8) | BA lead |
| A2 | Human check before content reaches `brain/` | v0.8 (owner): the application opens one PR per source document; the owner approves the spec and story format and merges each PR. The application never merges. | Owner |
| A3 | LLM provider | Owner decision, 2026-11-20: Groq (cloud, free tier) replaces the local Ollama model. Page text leaves the company network; compliance confirmation is open (A20). The model id is checked in the Groq console | Owner, Architect |
| A4 | Hosting | Developer laptop for v1 (confirmed by owner, v0.8) | Infra |
| A5 | Language of documents | English; other languages out of scope | BA lead |
| A6 | Scanned PDFs | Not supported (no OCR) | BA lead |
| A7 | Story granularity default | One story per distinct requirement heading (confirmed by owner, v0.8) | BA lead |
| A8 | Confluence MCP server | Owner names the server, transport (stdio or streamable HTTP), auth, and the list and get tool names. The client is built and fake-tested first; the live smoke test needs this | Owner, Platform team |
| A9 | Authentication | Internal use only; no SSO in v1 | Security |
| A10 | Is customer or personal data present in requirement documents? | Assumed no; if yes, FR-SEC-01 blocks and policy review is needed | Compliance |
| A11 | Confluence scope | **Superseded by v0.9:** live connection is in scope (owner request, 2026-11-19). The v0.8 text is kept in the change log | Owner |
| A12 | Blocked documents: keep or drop their text (FR-SEC-01 vs NFR-13) | Drop the text when a document is blocked; keep only type and location (confirmed by owner, v0.8) | Compliance |
| A13 | Location of the shared normalizer used by Confluence (Section 8.5 vs 8.6) | Move the normalizer to Application so Infrastructure does not reference Parsing | Architect |
| A14 | Generation cache key (FR-GEN-07) | Include granularity and model in the key, and store granularity on the Job (confirmed by owner, v0.8) | BA lead, Architect |
| A15 | Caller identity for audit without authentication (NFR-09, A9) | Not recorded for now (owner, v0.8); NFR-09 records timestamp and job ID only | Security |
| A16 | Allowed root folders for local sources (FR-SRC-01) | Allow-list; v1 is `brain/requirements/` of this repository (owner, v0.8); reject paths outside it | Security |
| A17 | Two open PRs changing the same file | Owner decision (v0.8): the latest PR is the one to merge. The application does not close older PRs; it reports them as superseded, and the owner closes them | Owner |
| A18 | First-run input | The spec itself, read from `brain/requirements/` (owner, v0.8). The run does not start until the plan is reviewed. The copy in `brain/requirements/` differs from the root spec; sync it before the run | Owner |
| A19 | Confluence spaces in scope | Allow-list in settings (FR-SRC-07). Owner, 2026-11-19: both the owner's personal space and the PM space are allowed. Keys are kept in settings, not in this document. The first run uses PM | Owner |
| A20 | Free LLM data policy | Groq sends page text to a cloud service (owner decision 2026-11-20). Compliance confirmation is open. Free cloud tiers may use submitted data for model training or have weaker data terms; using one needs compliance sign-off (A10) | Compliance |
| A21 | Confluence macro content | Closed 2026-11-20 (owner): the LLM reads the raw storage format, so macro content is sent as it is. No macro check is run | Owner |
| A22 | Automated publication | Scheduled runs open PRs and never merge (FR-GH-03). The owner reviews and merges each PR | Owner |
| A23 | Free LLM quality and limits | Quality is checked on the synthetic fixtures (Section 13) before first use. Free-tier caps and model changes are not controlled by us; a daily cap failure is reported per item, not retried indefinitely | Architect |
| A24 | Output in v0.9 | Summary only: summary, key points, open questions (7.5). No user stories are generated, per the owner's request of 2026-11-19. Story code (`StoryGenerator`, 7.4) is kept and unwired | Owner |
| A25 | Long pages | Text sent to the LLM over 60,000 characters fails with a reason in v0.9. Chunked summaries (FR-PRS-03) are deferred. Token use is measured on the first run. Accepted by the owner, 2026-11-20 | Owner, Architect |
| A26 | Input routing and sensitive pages | Storage text of 20,000 characters or fewer is sent as it is, macros included. Longer pages are sent as Markdown. Pages with sensitive data are blocked and never sent to the LLM (FR-SEC-01); redaction is not used. Owner, 2026-11-20 | Owner |

## 16. Acceptance Test Scenarios (Given / When / Then)

1. **Happy path (local)**: Given a folder with a valid DOCX requirement document, when the user selects it and runs a job, then a Story Set with ≥1 story and ≥1 AC per story is generated, rendered, and written to the local output folder (or one PR per document under `brain/`).
2. **Sensitive data block**: Given a document containing a 16-digit card-like number, when the job runs, then the item is marked Blocked, the value does not appear in the UI, API, or logs, and no LLM call is made for it.
3. **Schema failure**: Given the LLM returns invalid JSON twice, when the job runs, then the item is marked Failed with a reason, nothing is published for it, and the job continues with other items.
4. **Idempotent re-run**: Given a published document with no changes, when a new job runs, then the item status is Unchanged and no commit is created.
5. **Changed source**: Given a published document edited in the source folder, when a new job runs, then status is Changed and a new PR updates the existing file path on its own branch.
6. **Atomic publish**: Given the GitHub API fails on the third file, when publishing, then no branch or PR is left behind for that document and the job status is Failed.
7. **Deterministic render**: Given the same Story Set rendered twice, then the output is byte-identical.
8. **Confluence live (v0.9)**: Given an allow-listed space on the configured MCP server, when a scheduled run finds a changed page, then a Story Set is generated, the Markdown file is updated, and one PR is opened on a new branch. Nothing is merged.
9. **Free LLM unavailable**: Given the Groq service is unavailable, when a Job runs, then its items are marked Failed with a reason, nothing is written for them, and the Job still completes.
10. **Rule-based code kept**: Given the rule-based test suite, when it runs, then it passes with no edits, and no Job calls the rule-based generator.
11. **Summary output (v0.9)**: Given a Confluence page, when a job runs, then the written file has a Summary, Key Points, and Open Questions section (7.5) and no user story sections.

## 17. Spec-Driven Development Workflow

This specification is the single source of truth for the first build. Recommended flow:

1. **Spec** (this document) → reviewed and frozen as v1.0.
2. **Plan**: break each milestone (Section 14) into tasks with IDs referencing FR/NFR IDs.
3. **Tasks**: each task lists the requirement IDs it satisfies and its acceptance tests.
4. **Implement** test-first: write the acceptance tests from Section 16 and the FR acceptance criteria before the code.
5. **Verify**: traceability check — every FR/NFR has at least one passing test or a documented manual check.
6. **Change control**: changes to requirements are made in this document first (new version number), then in code.

Suggested repository layout for the spec and its artifacts:

```
docs/
├── spec/
│   ├── 00-spec.md            ← this document
│   ├── 01-plan.md
│   └── 02-tasks.md
├── adr/                      ← architecture decision records
└── templates/
    └── user-story.md.tmpl    ← Section 7.4 template as a file
```

## 18. Change Log

| Version | Date | Change |
|---|---|---|
| 0.1 | 2026-11-04 | Initial draft |
| 0.2 | 2026-11-05 | Removed "Users and Roles" section; renumbered sections; removed Non-Goals |
| 0.3 | 2026-11-05 | Removed review and approval steps; publishing is automatic at end of job; removed approve/reject/edit APIs and FR-REV requirements |
| 0.4 | 2026-11-05 | Added technical details: .NET 10 API, Angular 20 UI, solution scaffold, endpoint status, local development setup, conventions |
| 0.5 | 2026-11-05 | Removed scaffold, endpoint status, and local setup/installation details; kept technology stack, dependency rules, and conventions |
| 0.6 | 2026-11-05 | Removed direct-commit option (FR-GH-03). Added local output folder and per-job destination (FR-OUT-01 to FR-OUT-04). `brain` publication stays PR-only; a reviewer merges |
| 0.9 (rev. 2026-11-20b) | 2026-11-20 | Input routing by size: storage text up to 20,000 characters goes raw, longer pages go as Markdown (8.5, A26). Pages with sensitive data stay blocked, no redaction (FR-SEC-01, A26). Text over 60,000 characters fails with a reason (A25) |
| 0.9 (rev. 2026-11-20) | 2026-11-20 | The LLM reads the raw Confluence storage format (`convert_to_markdown` false); macros are not removed (8.5, A21 closed). Pages over 60,000 characters fail with a reason in v0.9 (A25) |
| 0.9 | 2026-11-19 | Phase 2 now in scope. Live Confluence through an MCP client, allow-listed spaces, transport and tool names as configuration (FR-SRC-05 to 09; 8.5; A8, A11 superseded). LLM is the only generator used by jobs, Ollama default (FR-GEN-01, 08; 8.5a; FR-SEC-03; A3 proposed for owner confirmation). Rule-based generator kept in code and unwired (FR-GEN-09). Output is a summary, not user stories (FR-GEN-10, 7.5, A24). Scheduled automated runs, PR-only (FR-AUT-01 to 04). New open items A19–A23. Scenarios 8–10 and milestones M6–M7 updated |
| 0.8 | 2026-11-16 | Owner decisions: publication is one branch and PR per source document (FR-GH-02/03/05/07 restored to PR mode); area names from a setting; blocked text dropped; default granularity one story per requirement heading; cache key includes granularity and model; Anthropic Claude confirmed; laptop hosting; allowed root `brain/requirements/`; service identity deferred (NFR-09); Confluence fake-tested only; first run is the spec itself, not started until plan review |
| 0.7 | 2026-11-16 | Output goes to a `brain/` folder at the repo root. Publication commits directly to `main` for now (superseded by v0.8; FR-GH-02/03 rewritten). `job_id` and `published_at` moved out of rendered files (FR-TRC-01, 7.2, 7.4). Confluence downgraded to S, with the seam built in v1 (FR-SRC-05). Open items A11–A17 added |
