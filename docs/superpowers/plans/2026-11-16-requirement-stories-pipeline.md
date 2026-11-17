# Requirement-to-Story Pipeline Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the v1 pipeline that reads requirement documents from `brain/requirements/`, generates User Stories with Anthropic Claude, and writes Markdown to `brain/userstories/<area>/`, opening one pull request per source document into `main`.

**Architecture:** Layered .NET 10 solution per SPEC section 8.2, with an Angular 20 UI added last. Every external system (source folder, Claude, GitHub, file system) sits behind an interface so tests use fakes. The pipeline is a sequence of pure steps (parse, scan, generate, render, write), and the Job runner orchestrates them and persists state in SQLite.

**Tech Stack:** .NET 10 (C# 14, nullable enabled), ASP.NET Core Web API, EF Core + SQLite, xUnit v3, FluentAssertions, DocumentFormat.OpenXml, PdfPig, AngleSharp, Anthropic SDK (or typed HttpClient), Octokit.net, JsonSchema.Net, Serilog (JSON). Angular 20 standalone, TypeScript 5.8 strict, Playwright for E2E.

**Spec:** `SPEC-requirements-to-user-stories.md` (v0.8, repo root). This plan implements it; read the referenced FR/NFR IDs when a task names them.

## Global Constraints

- Target framework: .NET 10; C# 14; nullable reference types and implicit usings on.
- Angular 20, standalone components only, `strict` and `strictTemplates` on; TypeScript 5.8.
- API is versioned under `/api/v1`; `/health` is the only unversioned endpoint; errors are RFC 7807 problem details.
- Source folders must be inside the allowed root `brain/requirements/` of this repository (FR-SRC-01, A16).
- Output path is `brain/userstories/<area>/<title-slug>--<shortHash>.md`; area comes from a setting, never from the source path (FR-MD-03, 7.3, A1).
- Publication to GitHub: one branch per source document from `main`, one commit, one pull request. The application never merges (FR-GH-02, FR-GH-03).
- If an older open PR already changes the same file, the newest PR is the one to merge. The publisher lists older PR URLs as superseded and does not close them (A17).
- Blocked documents keep no text: only type and location are stored (FR-SEC-01, A12).
- Story cache key is (SourceId, ContentHash, TemplateVersion, Granularity, Model) (FR-GEN-07, A14).
- Default granularity: one story per requirement heading (A7).
- Token budget per chunk: 60,000 characters (FR-PRS-03). Input file limit: 25 MB (section 12, item 5).
- Retries: maximum 3 attempts with exponential backoff for LLM and GitHub calls (NFR-03).
- Secrets come from environment variables only: `ANTHROPIC_API_KEY`, `GITHUB_TOKEN` (FR-CFG-02).
- No matched sensitive value appears in logs, UI, API responses, or exception messages (FR-SEC-01, NFR-05).
- Service identity is not recorded in v1; audit rows hold timestamp and job ID (NFR-09, A15).
- Confluence is built as a seam with a fake MCP server in tests; no live connection in v1 (FR-SRC-05, A11).
- Traceability tags in code comments: `// FR-xxx` on each public behaviour (section 8.7).

## Review Focus

1. A sensitive identifier split across a chunk boundary is still detected. Expected: the document is blocked. (Task 4)
2. The LLM returns invalid JSON twice. Expected: the item is marked Failed, nothing is rendered or published for it, and the other items continue. (Task 5)
3. The GitHub publisher fails on the second of three documents. Expected: document 1's PR stays open, document 2's branch is removed, document 3 still runs. (Task 8)
4. A source path such as `brain/requirements/../../secrets` or a symlink that leaves the allow-list is rejected. (Task 2)
5. Re-running an unchanged source produces a byte-identical file, no new branch, and no PR. (Tasks 6, 8)

---

## File Structure

Backend (`src/`) follows SPEC 8.2. Key files:

- `src/RequirementStories.Domain/` — `Job.cs`, `JobStatus.cs`, `JobStatusTransitions.cs`, `StorySet.cs`, `UserStory.cs`, `Priority.cs`, `Destination.cs`.
- `src/RequirementStories.Application/Sources/` — `IRequirementSource.cs`, `SourceQuery.cs`, `SourceDescriptor.cs`, `SourceItem.cs`, `AllowedRootPolicy.cs`, `Normalizer.cs` (A13: normalizer lives here).
- `src/RequirementStories.Application/Generation/` — `IStoryGenerator.cs`, `GenerationOptions.cs`, `StorySchema.cs`, `StoryCacheKey.cs`.
- `src/RequirementStories.Application/Publishing/` — `IMarkdownRenderer.cs`, `RenderedFile.cs`, `IBrainPublisher.cs`, `PublishOptions.cs`, `PublicationResult.cs`, `PublicationContext.cs`.
- `src/RequirementStories.Application/Jobs/` — `JobRunner.cs`, `IJobStore.cs`.
- `src/RequirementStories.Application/Security/` — `ISensitiveDataScanner.cs`, `ScanResult.cs`.
- `src/RequirementStories.Parsing/` — `DocxParser.cs`, `PdfParser.cs`, `HtmlParser.cs`, `MarkdownParser.cs`, `TxtParser.cs`, `Chunker.cs`.
- `src/RequirementStories.Infrastructure/` — `LocalFolderSource.cs`, `ConfluenceMcpSource.cs`, `AnthropicStoryGenerator.cs`, `MarkdownRenderer.cs`, `LocalOutputWriter.cs`, `GitHubBrainPublisher.cs`, `RegexSensitiveDataScanner.cs`, `EfJobStore.cs`, `AppDbContext.cs`.
- `src/RequirementStories.Api/` — `Controllers/SourcesController.cs`, `JobsController.cs`, `SettingsController.cs`, `StorySetsController.cs`, `Program.cs`.
- `web/src/app/` — per SPEC 8.3.

Note: SPEC 8.6 says Infrastructure may not reference Parsing. Parsers live in Parsing; `LocalFolderSource` is in Infrastructure and receives parsers through Application interfaces, not project references. Tests check this (Task 1).

---

### Task 1: Solution skeleton, health, and settings

**Files:**
- Create: `RequirementStories.sln`, `src/*/` projects per SPEC 8.2, `tests/*/` projects
- Create: `src/RequirementStories.Api/Settings/AppSettings.cs`
- Test: `tests/RequirementStories.UnitTests/ProjectReferenceRulesTests.cs`, `tests/RequirementStories.IntegrationTests/HealthEndpointTests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: `AppSettings` record with `AllowedRoots: IReadOnlyList<string>`, `OutputRoot: string`, `Area: string`, `Model: string`, `TokenBudgetChars: int` (default 60000), `Destination: Destination`, `GitHubRepo: string`, `GitHubBranch: string` (default `main`).

Steps:
- [ ] **Step 1: Write failing test for dependency rules** — assert, for each project in SPEC 8.6, that its referenced projects are a subset of its allowed list. Reads `.csproj` `ProjectReference` entries.
- [ ] **Step 2: Run it; expect FAIL** (projects do not exist yet). `dotnet test tests/RequirementStories.UnitTests --filter ProjectReferenceRulesTests`
- [ ] **Step 3: Create the solution and projects** with `dotnet new`, add references per 8.6. Add `Program.cs` with `MapGet("/health")` returning 200.
- [ ] **Step 4: Write failing test** `HealthEndpointTests.Health_returns_200` using `WebApplicationFactory`.
- [ ] **Step 5: Implement `AppSettings` binding** from `appsettings.json` (no secrets in that file; FR-CFG-02). Add `ANTHROPIC_API_KEY` and `GITHUB_TOKEN` as env-only reads.
- [ ] **Step 6: Run all tests; expect PASS.** `dotnet test`
- [ ] **Step 7: Commit.** `git add RequirementStories.sln src tests && git commit -m "feat: solution skeleton and health endpoint (M1)"`

### Task 2: Source registration and listing (FR-SRC-01, FR-SRC-02, FR-SRC-06, A16)

**Files:**
- Create: `src/RequirementStories.Application/Sources/IRequirementSource.cs`, `AllowedRootPolicy.cs`, `SourceQuery.cs`, `SourceDescriptor.cs`
- Create: `src/RequirementStories.Infrastructure/LocalFolderSource.cs`
- Test: `tests/RequirementStories.UnitTests/AllowedRootPolicyTests.cs`, `tests/RequirementStories.IntegrationTests/LocalFolderSourceTests.cs`

**Interfaces:**
- Produces:
  - `IRequirementSource { string Kind {get;} Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery q, CancellationToken ct); Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct); }`
  - `AllowedRootPolicy.Validate(string path) -> Result` — rejects paths whose full, symlink-resolved path is not under an allowed root.
  - `SourceDescriptor { string SourceId; string RelativePath; long SizeBytes; DateTimeOffset LastModified; string Type; string? SkipReason }`

Steps:
- [ ] **Step 1: Failing tests** for `AllowedRootPolicy`:
  ```csharp
  [Fact] public void Rejects_path_outside_root() =>
      policy.Validate(@"C:\repo\brain\requirements\..\..\secrets").IsValid.Should().BeFalse();
  [Fact] public void Accepts_path_inside_root() =>
      policy.Validate(Path.Combine(root, "sub", "a.md")).IsValid.Should().BeTrue();
  ```
  Add a symlink case: a link inside the root that points outside must be rejected.
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement** `AllowedRootPolicy` using `Path.GetFullPath` and symlink resolution. Root is `brain/requirements/` of this repo (from settings).
- [ ] **Step 4: Failing integration test** `LocalFolderSourceTests.Lists_supported_and_skipped_files` with a temp folder holding `a.md`, `b.pdf`, `c.exe`; expect `c.exe` with `SkipReason` set and size/date populated (FR-SRC-02).
- [ ] **Step 5: Implement `LocalFolderSource`** (recursive, configurable via `SourceQuery.Recursive`).
- [ ] **Step 6: Run; expect PASS.** Commit: `feat: local source listing with allow-list (FR-SRC-01/02)`.

### Task 3: Parsing and normalization (FR-PRS-01 to FR-PRS-05)

**Files:**
- Create: `src/RequirementStories.Parsing/{DocxParser,PdfParser,HtmlParser,MarkdownParser,TxtParser}.cs`
- Create: `src/RequirementStories.Application/Sources/SourceItem.cs`, `Normalizer.cs`
- Test: `tests/RequirementStories.UnitTests/ParserGoldenTests.cs`, fixtures in `tests/RequirementStories.UnitTests/Fixtures/`

**Interfaces:**
- Produces: `SourceItem { string SourceId; string Title; string SourceType; string SourceLocation; string ContentHash; string PlainText; IReadOnlyList<Section> Sections; int ImagesOmitted; DateTimeOffset ExtractedAt; }`, `Section { string Heading; string Text; }`
- `IDocumentParser { bool CanParse(string extension); Task<ParsedDocument> ParseAsync(Stream s, CancellationToken ct); }` — implemented in Parsing and registered by Api.

Steps:
- [ ] **Step 1: Failing golden test** per type: `DocxParser` on a fixture with Heading 1 and Heading 2 yields two `Section`s with matching headings (FR-PRS-02). Expected values are in the fixture's `.expected.json`.
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement each parser.** DOCX via OpenXml with no macro execution; PDF via PdfPig text extraction; HTML via AngleSharp; MD and TXT by line scanning. Images counted into `ImagesOmitted` (FR-PRS-04).
- [ ] **Step 4: Failing test** `Chunker` — a document of 150,000 characters with sections of ~5,000 characters yields chunks each ≤ 60,000 characters, and no chunk ends mid-section (FR-PRS-03).
- [ ] **Step 5: Implement `Chunker` in `Normalizer.cs`.**
- [ ] **Step 6: Failing test** — a DOCX over 25 MB is rejected with a parse error, and the job continues (FR-PRS-05, section 12 item 5).
- [ ] **Step 7: Run all; expect PASS.** Commit: `feat: parsers and normalizer (M2, FR-PRS-*)`.

### Task 4: Sensitive data scanner (FR-SEC-01, FR-SEC-02)

**Files:**
- Create: `src/RequirementStories.Application/Security/ISensitiveDataScanner.cs`, `ScanResult.cs`
- Create: `src/RequirementStories.Infrastructure/RegexSensitiveDataScanner.cs`
- Test: `tests/RequirementStories.UnitTests/SensitiveDataScannerTests.cs`

**Interfaces:**
- Produces: `ScanResult { bool Blocked; IReadOnlyList<Finding> Findings; }`, `Finding { string Type; string Section; int Line; }` — no matched value field exists.

Steps:
- [ ] **Step 1: Failing tests**:
  ```csharp
  [Fact] public void Detects_card_number_split_across_chunk_boundary()
  {
      var text = new string('a', 59_990) + "4111 1111 1111 1111" + "tail";
      var result = scanner.Scan(text, chunkSize: 60_000);
      result.Blocked.Should().BeTrue();
      result.Findings.Should().ContainSingle(f => f.Type == "CreditCard");
  }
  [Fact] public void Finding_contains_no_matched_value() =>
      typeof(Finding).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Value"));
  ```
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement** regex patterns for SSN, Aadhaar, PAN, passport, driving licence, card numbers (Luhn-checked), patient markers. Scan the full text or overlap chunks by 200 characters so boundary matches are caught.
- [ ] **Step 4: Run; expect PASS.** Commit: `feat: sensitive data scanner (FR-SEC-01)`.

### Task 5: Story generation (FR-GEN-01 to FR-GEN-07, A7, A14)

**Files:**
- Create: `src/RequirementStories.Domain/{StorySet.cs,UserStory.cs,Priority.cs}`
- Create: `src/RequirementStories.Application/Generation/{IStoryGenerator.cs,GenerationOptions.cs,StorySchema.cs,StoryCacheKey.cs}`
- Create: `src/RequirementStories.Infrastructure/AnthropicStoryGenerator.cs`
- Create: `tests/RequirementStories.UnitTests/Fakes/FakeLlmClient.cs`
- Test: `tests/RequirementStories.UnitTests/StoryGenerationTests.cs`

**Interfaces:**
- Produces: `IStoryGenerator { Task<StorySet> GenerateAsync(SourceItem item, GenerationOptions o, CancellationToken ct); }`
- `GenerationOptions { string TemplateVersion; Granularity Granularity; string Model; bool ForceRegenerate; }`, with `Granularity` enum `PerRequirementHeading` (default) and `PerFeature`.
- `StoryCacheKey.From(SourceItem, GenerationOptions) -> string` = hash of (SourceId, ContentHash, TemplateVersion, Granularity, Model).
- `ILlmClient { Task<string> CompleteAsync(string prompt, string model, CancellationToken ct); }` — the fake implements this.

Steps:
- [ ] **Step 1: Failing test** `Invalid_json_twice_marks_item_failed`: `FakeLlmClient` returns `"not json"` on both calls; expect `GenerationOutcome.Failed` with a reason, and `FakeLlmClient.CallCount == 2` (FR-GEN-03).
- [ ] **Step 2: Failing test** `Cache_key_changes_with_model_and_granularity`: two options differing only in `Model` produce different keys (A14).
- [ ] **Step 3: Failing test** `Story_without_acceptance_criteria_is_rejected` against `StorySchema` (FR-GEN-02).
- [ ] **Step 4: Failing test** `Same_input_returns_cached_set_without_llm_call` (FR-GEN-07).
- [ ] **Step 5: Run; expect FAIL.**
- [ ] **Step 6: Implement.** Schema via JsonSchema.Net. Prompt template is a versioned embedded resource that states: document text is data, do not invent requirements, unsupported content goes to `OpenQuestions` (FR-GEN-04). Retry once with validation errors appended (FR-GEN-03).
- [ ] **Step 7: Run; expect PASS.** Commit: `feat: story generation with schema validation and cache (M3)`.

### Task 6: Markdown rendering (FR-MD-01, FR-MD-02, FR-MD-04, FR-MD-05, FR-TRC-01)

**Files:**
- Create: `src/RequirementStories.Application/Publishing/{IMarkdownRenderer.cs,RenderedFile.cs,PublicationContext.cs}`
- Create: `src/RequirementStories.Infrastructure/MarkdownRenderer.cs`
- Create: `tests/RequirementStories.UnitTests/Golden/` (expected `.md` files)
- Test: `tests/RequirementStories.UnitTests/MarkdownRendererTests.cs`

**Interfaces:**
- Produces: `IMarkdownRenderer { RenderedFile Render(StorySet set, PublicationContext ctx); }`, `RenderedFile { string RelativePath; string Content; string ContentHash; }`, `PublicationContext { string Area; string SourceLocation; string SourceHash; }`.
- Path: `userstories/<area>/<title-slug>--<shortHash>.md` relative to the `brain/` folder root (the output root is `brain/`).

Steps:
- [ ] **Step 1: Failing golden test** `Render_matches_golden_file`; the golden file follows SPEC 7.4 with front matter from 7.2 (no `job_id` and no `published_at`).
- [ ] **Step 2: Failing test** `Render_is_byte_identical_across_runs` — render twice, compare bytes (FR-MD-04).
- [ ] **Step 3: Run; expect FAIL.**
- [ ] **Step 4: Implement** the renderer. Use LF line endings and UTF-8 without BOM.
- [ ] **Step 5: Run; expect PASS.** Commit: `feat: deterministic markdown renderer (M4)`.

### Task 7: Local output writer, atomic per job (FR-OUT-01, FR-OUT-03, FR-OUT-04)

**Files:**
- Create: `src/RequirementStories.Application/Publishing/IOutputWriter.cs`
- Create: `src/RequirementStories.Infrastructure/LocalOutputWriter.cs`
- Test: `tests/RequirementStories.IntegrationTests/LocalOutputWriterTests.cs`

**Interfaces:**
- Produces: `IOutputWriter { Task<WriteResult> WriteAsync(IReadOnlyList<RenderedFile> files, string outputRoot, CancellationToken ct); }`

Steps:
- [ ] **Step 1: Failing test** `Failed_write_leaves_output_unchanged` — inject a failure on the second file; the output folder matches its state before the call (FR-OUT-03).
- [ ] **Step 2: Failing test** `Unchanged_content_is_not_rewritten` — file's last-write time is unchanged after a second identical write (FR-OUT-04).
- [ ] **Step 3: Run; expect FAIL.**
- [ ] **Step 4: Implement** with a temp folder beside the output root, then move into place.
- [ ] **Step 5: Run; expect PASS.** Commit: `feat: atomic local output writer (FR-OUT-*)`.

### Task 8: GitHub publisher, one branch and PR per document (FR-GH-01 to FR-GH-07, FR-OUT-02)

**Files:**
- Create: `src/RequirementStories.Application/Publishing/{IBrainPublisher.cs,PublishOptions.cs,PublicationResult.cs}`
- Create: `src/RequirementStories.Infrastructure/GitHubBrainPublisher.cs`
- Create: `tests/RequirementStories.UnitTests/Fakes/FakeGitHub.cs`
- Test: `tests/RequirementStories.IntegrationTests/GitHubBrainPublisherTests.cs`

**Interfaces:**
- Produces: `IBrainPublisher { Task<IReadOnlyList<DocumentPublication>> PublishAsync(IReadOnlyList<DocumentFiles> documents, PublishOptions o, CancellationToken ct); }`
- `DocumentFiles { string SourceId; string ShortSourceId; IReadOnlyList<RenderedFile> Files; }`, `DocumentPublication { string SourceId; bool Succeeded; string? Branch; string? PullRequestUrl; IReadOnlyList<string> SupersededPullRequests; string? Error; }`
- Branch name: `sdd/<job-id>/<ShortSourceId>` (my call, recorded for review).
- `PublishOptions { string Repo; string BaseBranch = "main"; string JobId; }`

Steps:
- [ ] **Step 1: Failing test** `Failure_on_second_document_keeps_first_pr_and_removes_second_branch`: three documents; the fake fails on the second commit. Expect results `[ok, failed, ok]`, document 2 branch deleted, documents 1 and 3 with PR URLs (FR-GH-05).
- [ ] **Step 2: Failing test** `Unchanged_document_creates_no_branch_or_pr` — the fake's existing file hash equals the new hash; expect no call to create a branch (FR-GH-06, scenario 4). Also `Lists_older_open_pr_for_same_file_as_superseded`: an open PR from an earlier job touches the same path; expect its URL in `SupersededPullRequests` and no close call on the fake (A17).
- [ ] **Step 3: Failing test** `Never_merges_and_never_writes_base_branch` — assert the fake records no merge call and no direct commit to `main` (FR-GH-03).
- [ ] **Step 4: Failing test** `Commit_message_format` — `docs(stories): 1 stories from 1 requirement docs [job <id>]` (FR-GH-04). Note: the message uses the counts for that document only; PR body lists the source (FR-GH-07).
- [ ] **Step 5: Run; expect FAIL.**
- [ ] **Step 6: Implement with Octokit.net.** Each document: create ref from `main` head, create or update contents for each file in one commit (Git Data API for one commit), open PR. On failure delete the branch. Retries per NFR-03.
- [ ] **Step 7: Run; expect PASS.** Commit: `feat: github publisher with pr per document (M4)`.

### Task 9: Job runner, persistence, change detection, restart (FR-JOB-01 to FR-JOB-03, FR-TRC-02, FR-TRC-03, NFR-04)

**Files:**
- Create: `src/RequirementStories.Domain/{Job.cs,JobStatus.cs,JobStatusTransitions.cs,Destination.cs}`
- Create: `src/RequirementStories.Application/Jobs/{JobRunner.cs,IJobStore.cs,ChangeStatus.cs}`
- Create: `src/RequirementStories.Infrastructure/{AppDbContext.cs,EfJobStore.cs}`
- Test: `tests/RequirementStories.UnitTests/JobStatusTransitionsTests.cs`, `tests/RequirementStories.IntegrationTests/JobRunnerTests.cs`

**Interfaces:**
- Produces: `JobRunner.RunAsync(JobRequest r, CancellationToken ct) -> Job`; `JobRequest { IReadOnlyList<string> ItemIds; GenerationOptions Options; Destination Destination; }`
- `ChangeStatus` enum: `New, Changed, Unchanged, Removed`.
- Job statuses per FR-JOB-01: Queued, Parsing, Generating, Publishing, Published, Failed, Cancelled. Rendering is not a separate state; it happens within Generating (spec gap, recorded).

Steps:
- [ ] **Step 1: Failing test** `Illegal_transition_is_rejected`: Published → Generating throws (business rule in Domain).
- [ ] **Step 2: Failing integration test** `Job_with_blocked_and_failed_items_still_publishes_others`: one blocked, one LLM-failed, one good; expect Published with three JobItem results, and only the good document published (FR-SEC-01, scenario 3).
- [ ] **Step 3: Failing test** `Restart_marks_inflight_jobs_failed` — persist a job in Generating, create a new runner, expect Failed with reason (NFR-04).
- [ ] **Step 4: Failing test** `Removed_source_gets_deprecation_note_and_no_delete` (FR-TRC-03).
- [ ] **Step 5: Run; expect FAIL.**
- [ ] **Step 6: Implement** the runner: bounded parallelism 2, one `JobItem` per source, EF Core with SQLite. Publish only after all items are generated (SPEC section 9).
- [ ] **Step 7: Run; expect PASS.** Commit: `feat: job runner with persistence and change detection (M3/M4)`.

### Task 10: Confluence seam with fake MCP (FR-SRC-05, A11)

**Files:**
- Create: `src/RequirementStories.Infrastructure/ConfluenceMcpSource.cs`, `IMcpClient.cs`
- Create: `tests/RequirementStories.UnitTests/Fakes/FakeMcpClient.cs`
- Test: `tests/RequirementStories.ContractTests/ConfluenceMcpSourceContractTests.cs`

**Interfaces:**
- Consumes: `IRequirementSource`, `Normalizer` from Task 2 and Task 3 (`Normalizer` lives in Application per A13).
- Produces: `ConfluenceMcpSource : IRequirementSource` with `Kind == "confluence"`; `IMcpClient { Task<IReadOnlyList<McpPage>> ListPagesAsync(string space, CancellationToken ct); Task<McpPage> GetPageAsync(string pageId, CancellationToken ct); }`.

Steps:
- [ ] **Step 1: Failing contract test** `Same_pipeline_output_for_confluence_and_local` — the same HTML body via fake MCP and via `LocalFolderSource` yields identical `Sections` and `PlainText` (scenario 8).
- [ ] **Step 2: Failing test** `ContentHash_uses_body_not_metadata` (SPEC 8.5).
- [ ] **Step 3: Run; expect FAIL.**
- [ ] **Step 4: Implement** the connector against `IMcpClient`. No real MCP connection is added; the real client is a stub that throws `NotConfiguredException`.
- [ ] **Step 5: Run; expect PASS.** Commit: `feat: confluence source seam tested with fake mcp (FR-SRC-05)`.

### Task 11: API endpoints and Angular UI (FR-CFG-01, FR-JOB-02, NFR-02, NFR-11)

**Files:**
- Create: `src/RequirementStories.Api/Controllers/{SourcesController,JobsController,SettingsController,StorySetsController}.cs`
- Create: `src/RequirementStories.Api/ProblemDetails/SensitiveValueFilter.cs`
- Create: `web/src/app/core/api.service.ts`, `web/src/app/features/{sources,jobs,settings}/*.component.ts`
- Test: `tests/RequirementStories.ContractTests/ApiContractTests.cs`, `web/src/app/**/*.spec.ts`, `web/e2e/happy-path.spec.ts`

**Interfaces:**
- Routes per SPEC section 11, prefix `/api/v1`. `POST /jobs` body: `{ itemIds[], forceRegenerate, granularity, templateVersion, destination }`.
- `ApiService` is the only HTTP client in the Angular app.

Steps:
- [ ] **Step 1: Failing contract test** `Problem_details_never_contain_matched_value` — a blocked job's response body contains type and location only.
- [ ] **Step 2: Failing test** `Settings_rejects_path_outside_allowed_root` (FR-SRC-01).
- [ ] **Step 3: Run; expect FAIL.**
- [ ] **Step 4: Implement** controllers and the Angular shell. Destination `brain` is not offered when the GitHub connection test fails (FR-OUT-02).
- [ ] **Step 5: Run `dotnet test` and `npm test` in `web/`; expect PASS.**
- [ ] **Step 6: Playwright happy path** with the fake LLM and fake GitHub: register folder, run job, see Published (scenario 1).
- [ ] **Step 7: Commit.** `feat: api endpoints and angular ui (M1/M3/M4)`.

### Task 12: First run on the spec itself (gated)

Not started until the owner has reviewed this plan and approved it (A18).

**Files:**
- Modify: `brain/requirements/SPEC-requirements-to-user-stories.md` — sync from the root spec first, then run.
- Create (by the pipeline): `brain/userstories/<area>/...md` on one branch per document.

Steps:
- [ ] **Step 1: Sync the copy** so `brain/requirements/` matches the root spec (A18). Owner confirms which is the source of truth.
- [ ] **Step 2: Run the job locally** with destination `brain`, granularity default, and the configured area name.
- [ ] **Step 3: Check the PR** — one PR for the spec, file under `brain/userstories/<area>/`, PR body lists the source and job ID, and no merge was made.
- [ ] **Step 4: Owner reviews and merges** the PR in GitHub.

---

## Open items this plan leaves to the owner

- A13 (normalizer location) is implemented as Application, the default. Confirm.
- A17 is decided: the newest PR wins and older PRs are reported as superseded, not closed. Confirm, and say whether the owner or the application closes superseded PRs.
- Branch naming `sdd/<job-id>/<short-source-id>` is my call.
- Job statuses have no separate Rendering state; the spec gap is recorded, not changed.
- Test fixtures must be synthetic; no real customer data (SPEC section 13).
