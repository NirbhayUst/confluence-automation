# Confluence Live, Free LLM Summaries, and Automated Runs Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Read the owner's personal Confluence space and the PM space through the `mcp-atlassian` MCP server, summarise each changed page with a local free LLM (Ollama) into a summary document (summary, key points, open questions, no user stories), write Markdown, and run this unattended on a schedule that only processes changed pages.

**Architecture:** The app is an MCP client. `StdioMcpClient` speaks JSON-RPC over the server's stdin/stdout, and `ConfluenceMcpClient` maps two MCP tools onto the existing `IMcpClient` seam. `OllamaLlmClient` is the `ILlmClient` the pipeline uses. A `SummaryGenerator`, built on the same pattern as `StoryGenerator` (prompt, schema validation, retry, cache), produces the summary. The existing `StorySet` carries it, and the Markdown renderer writes the summary layout. No other generator is registered. A scheduled background service lists pages, classifies them by hash against a store of last-written hashes, and runs jobs only for new or changed pages.

**Tech Stack:** .NET 10 (C# 14), ASP.NET Core, EF Core + SQLite, xUnit v3 with FluentAssertions, `System.Diagnostics.Process` for stdio, `HttpClient` for Ollama. External: `mcp-atlassian` 0.24.6 at `C:/Users/315606/.venvs/mcp-atlassian/Scripts/mcp-atlassian.exe`; Ollama with `qwen3:8b` at `http://localhost:11434`.

**Spec:** `SPEC-requirements-to-user-stories.md` (v0.9, repo root). This plan implements FR-SRC-05 to 09, FR-GEN-01, 08, 09, 10, FR-SEC-03, FR-AUT-01 to 04, sections 7.5, 8.5 and 8.5a, and A19 and A24.

**Status:** approved by the owner on 2026-11-20. Scope is Phase 2 only. Phase 1 (Tasks 1 to 9 of the original plan, per its ledger) is already implemented and is not repeated here. Execution is native, run by the owner.

**Relation to the original plan:** this plan supersedes Task 10 of `docs/superpowers/plans/2026-11-16-requirement-stories-pipeline.md` (the fake-only seam). Task 11 (API and UI) and Task 12 (first run on the spec) stay in the original plan. Task 12 runs after Task 10 of this plan.

## Owner decisions this plan uses

- **Output:** a summary per page: a summary paragraph, key points, and open questions. No user stories are generated in v0.9 (A24, owner 2026-11-19).
- **Input (owner, 2026-11-19):** any Confluence page in an allowed space. Pages arrive two ways: on the schedule (every page in the space), and on demand by full URL (FR-SRC-10). Bare page IDs and short links are not accepted, because the space cannot be checked before the page is read.
- **Input routing (owner, 2026-11-20; A26):** storage text of 20,000 characters or fewer is read by the LLM as it is, macros included. Longer pages are read as Markdown. Pages with sensitive data are blocked and never sent to the LLM. Redaction is not used. Nothing is removed or checked before the summary, so macro content is not skipped.
- **Generation:** the LLM is the only generator. There is no per-job choice, because choosing per run is manual work.
- **A3 (owner, 2026-11-20):** Groq (cloud, free tier) replaces the local Ollama model. Page text leaves the company network; compliance confirmation is open (A20).
- **A8:** the server is `mcp-atlassian`, run locally over stdio, with `--read-only`. Credentials are `CONFLUENCE_URL`, `CONFLUENCE_USERNAME`, and `CONFLUENCE_API_TOKEN`, inherited from the Windows user environment.
- **A19 (owner, 2026-11-19):** the allow-list is the owner's personal space and the PM space. Their keys live in user configuration (`App:ConfluenceSpaces`) and are never written into the spec, the plan, or any committed file. The first run uses the owner's personal space, which holds one document (owner, 2026-11-20).
- **A21 (closed, owner 2026-11-20):** no macro check. The LLM reads the raw storage format, so macro content is included.
- **Schedules** live in configuration for v0.9. Persisting them in the database is deferred (Section 10 of the spec is updated to say so in Task 1).

## Global Constraints

- `RuleBasedStoryGenerator.cs` and `StoryGenerator.cs` are not modified and are not registered in DI. Verify with `git diff --stat -- src/RequirementStories.Application/Generation/RuleBasedStoryGenerator.cs src/RequirementStories.Application/Generation/StoryGenerator.cs` (must print nothing). Their existing tests pass with no edits (FR-GEN-09).
- Output is a summary only in v0.9 (FR-GEN-10, A24). The summary schema rejects any story field.
- Secrets come only from environment variables: `CONFLUENCE_API_TOKEN`, `ANTHROPIC_API_KEY`, `GITHUB_TOKEN` (FR-CFG-02). No secret is a property of `AppSettings`, read from `appsettings*.json`, or written to a log, exception message, or API response.
- The LLM sends text only to the Groq API (`https://api.groq.com`), the one provider in v0.9 (FR-SEC-03; owner decision 2026-11-20).
- Confluence reads go only to spaces on the allow-list `App:ConfluenceSpaces` (FR-SRC-07). The MCP server always runs with `--read-only`.
- Publication to `brain` stays PR-only. No code path merges or commits to `main` (FR-GH-03).
- Matched sensitive values are never stored or shown (FR-SEC-01). A blocked page keeps only type and location (A12), and is never sent to the LLM. Redaction is not used.
- Fixtures are synthetic. Real Confluence content and space keys are never committed to tests or docs.
- Every public behaviour carries a `// FR-xxx` or `// SPEC 8.x` tag. Each task ends with a commit.

## Review Focus

1. A Confluence page containing a 16-digit card-like number is blocked, makes no LLM call, and the number appears in no log, job record, or response. (Task 9)
2. Ollama is not running. Expected: each item is Failed with a reason, nothing is written for it, and the job completes (scenario 9). (Tasks 2, 9)
3. A page or space outside `App:ConfluenceSpaces` is rejected at both list and get, before any MCP call that reads its content. (Tasks 6, 9)
4. The MCP child process hangs or dies mid-call. Expected: the call times out, the item fails, the child process is killed on dispose, and no job is left Running. (Task 4)
5. A page title with non-ASCII characters, slashes, or a leading dot produces a deterministic ASCII file name inside `brain/userstories/<area>/` and cannot escape that folder. (Task 9)
6. A scheduled run over an unchanged space makes zero LLM calls and changes no file (FR-AUT-03). (Tasks 7, 8, 9)

---

## File Structure

- `src/RequirementStories.Application/Generation/SummarySchema.cs` — new, JSON schema and validation for the summary (FR-GEN-10).
- `src/RequirementStories.Application/Generation/SummaryPrompt.cs` — new, the summary prompt.
- `src/RequirementStories.Application/Generation/SummaryGenerator.cs` — new, `IStoryGenerator` that returns a summary in a `StorySet` with no stories.
- `src/RequirementStories.Domain/StorySet.cs` — modified (`KeyPoints` and `OpenQuestions` as trailing parameters, default empty).
- `src/RequirementStories.Infrastructure/MarkdownRenderer.cs` — modified (summary layout when the set has no stories; story layout unchanged).
- `src/RequirementStories.Application/Publishing/IPublishedHashStore.cs` — new port.
- `src/RequirementStories.Application/Jobs/ScheduledRunPlanner.cs` — new pure planner (which pages to run).
- `src/RequirementStories.Infrastructure/OllamaLlmClient.cs` — new `ILlmClient`, the only LLM client registered.
- `src/RequirementStories.Infrastructure/Mcp/IMcpTransport.cs`, `ProcessMcpTransport.cs`, `StdioMcpClient.cs` — new stdio JSON-RPC client.
- `src/RequirementStories.Infrastructure/IMcpClient.cs` — modified (summary type, `SpaceKey`, markdown body).
- `src/RequirementStories.Infrastructure/ConfluenceMcpClient.cs` — new, `IMcpClient` over `StdioMcpClient`.
- `src/RequirementStories.Infrastructure/ConfluenceMcpSource.cs` — modified (allow-list, markdown parse).
- `src/RequirementStories.Infrastructure/EfPublishedHashStore.cs` — new, table `PublishedFile`.
- `src/RequirementStories.Api/Settings/AppSettings.cs` — modified (new fields).
- `src/RequirementStories.Api/Jobs/JobRunnerFactory.cs` and `ScheduledRunService.cs` — new.
- `src/RequirementStories.Api/Program.cs` — modified DI.
- `tests/RequirementStories.UnitTests/Fakes/FakeMcpClient.cs` — modified to the new interface.
- `tests/RequirementStories.UnitTests/Mcp/`, `Generation/`, `Settings/` — new unit tests.
- `tests/RequirementStories.ContractTests/ConfluenceMcpSourceContractTests.cs` — new.
- `tests/RequirementStories.IntegrationTests/ConfluenceLiveJobTests.cs` — new.
- `docs/superpowers/notes/2026-11-19-confluence-smoke-results.md` — new, Task 10 output (no secrets or space keys).

---

### Task 0: Baseline

**Files:** none changed.

- [ ] **Step 1: Record the starting test counts**

Run: `dotnet test RequirementStories.sln`
Expected: all projects pass. Write the counts into the commit message of Task 1.

- [ ] **Step 2: Confirm the story generator and rule-based generator are clean**

Run: `git status --short src/RequirementStories.Application/Generation/`
Expected: no line for `RuleBasedStoryGenerator.cs` or `StoryGenerator.cs`.

---

### Task 1: Settings and spec alignment (FR-CFG-01, FR-CFG-02, section 8.5a)

**Files:**
- Modify: `src/RequirementStories.Api/Settings/AppSettings.cs`
- Modify: `SPEC-requirements-to-user-stories.md` (section 10 `Schedule` note, A21 default)
- Test: `tests/RequirementStories.UnitTests/Settings/AppSettingsTests.cs`

**Interfaces:**
- Produces: `AppSettings` gains `OllamaBaseUrl` (`string`, `"http://localhost:11434"`), `OllamaModel` (`string`, `"qwen3:8b"`), `ConfluenceCommand` (`string`, `""`), `ConfluenceArgs` (`IReadOnlyList<string>`, `["--read-only"]`), `ConfluenceSpaces` (`IReadOnlyList<string>`, `[]`; the owner sets the two keys, personal and PM, in user configuration, never in a committed file), `SchedulesEnabled` (`bool`, `false`), `Schedules` (`IReadOnlyList<ScheduleSettings>`, `[]`). New record `ScheduleSettings(string Name, string Space, int IntervalHours, string Destination)`.

Steps:
- [ ] **Step 1: Failing test** `Defaults_keep_schedules_off` — asserts `SchedulesEnabled == false`, `Schedules` empty, `OllamaBaseUrl == "http://localhost:11434"`, `OllamaModel == "qwen3:8b"`, `ConfluenceSpaces` empty.
- [ ] **Step 2: Failing test** `No_secret_property_on_settings` — reflection over `AppSettings` properties; none name `Token`, `ApiKey`, `Secret`, or `Password`. (FR-CFG-02)
- [ ] **Step 3: Run; expect FAIL** (`dotnet test tests/RequirementStories.UnitTests --filter "FullyQualifiedName~AppSettingsTests"`).
- [ ] **Step 4: Implement** the fields above, each with a `// FR-CFG-01` comment. Do not add any secret field.
- [ ] **Step 5: Spec alignment.** In section 10 add "Schedules are configuration in v0.9; persisting them is deferred". In A21 record the page 459002 default as "proposed, owner to confirm".
- [ ] **Step 6: Run; expect PASS.** Commit: `feat: v0.9 settings (FR-CFG-01, FR-CFG-02)`.

---

### Task 2: Ollama LLM client (FR-GEN-08)

**Files:**
- Create: `src/RequirementStories.Infrastructure/OllamaLlmClient.cs`
- Test: `tests/RequirementStories.UnitTests/Generation/OllamaLlmClientTests.cs`

**Interfaces:**
- Consumes: `ILlmClient` (`Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)`).
- Produces: `public sealed class OllamaLlmClient(HttpClient http, string formatSchemaJson) : ILlmClient`. The schema is passed in by the composition root (`SummarySchema.SchemaText`, Task 3), so this task has no dependency on Task 3.

Request sent (exact keys):
```json
{ "model": "<model>", "messages": [ { "role": "user", "content": "<prompt>" } ],
  "stream": false, "format": <formatSchemaJson parsed as JSON>, "options": { "temperature": 0 } }
```
Response read: `message.content` (string).

Steps:
- [ ] **Step 1: Failing tests** with a fake `HttpMessageHandler` and a small test schema:
  - `Request_is_post_api_chat_with_stream_false_and_schema_format` — path `/api/chat`, `stream` is `false`, `format` is the supplied schema object, `options.temperature` is `0`.
  - `Returns_message_content`.
  - `Non_success_status_throws_HttpRequestException_with_status_only` — the message names the status code and not the prompt.
  - `Connection_refused_propagates_as_HttpRequestException` (scenario 9).
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement.** One attempt, no retry loop: local calls fail fast. The `HttpClient` timeout is 5 minutes (a local model is slow). Add `// FR-GEN-08`.
- [ ] **Step 4: Run; expect PASS.** Commit: `feat: ollama llm client behind ILlmClient (FR-GEN-08)`.

---

### Task 3: Summary generator and summary output (FR-GEN-01, FR-GEN-09, FR-GEN-10, 7.5, A24)

**Files:**
- Create: `src/RequirementStories.Application/Generation/SummarySchema.cs`, `SummaryPrompt.cs`, `SummaryGenerator.cs`
- Modify: `src/RequirementStories.Application/Sources/SourceModels.cs` (add `string? RawContent = null` as the last parameter of `SourceItem`, the raw storage text the summary reads)
- Modify: `src/RequirementStories.Domain/StorySet.cs` (add `KeyPoints` and `OpenQuestions` as trailing parameters, type `IReadOnlyList<string>`, default `[]`; existing constructions still compile)
- Modify: `src/RequirementStories.Infrastructure/MarkdownRenderer.cs` (when `Stories` is empty, render the 7.5 summary layout; the story layout is unchanged)
- Modify: `src/RequirementStories.Api/Program.cs` — `ILlmClient` is `OllamaLlmClient(new HttpClient { BaseAddress = OllamaBaseUrl }, SummarySchema.SchemaText)`; `IStoryGenerator` is `SummaryGenerator`. The `RuleBasedStoryGenerator`, `StoryGenerator`, and `AnthropicLlmClient` registrations are removed. All three classes stay in the code, unchanged and unregistered.
- Test: `tests/RequirementStories.UnitTests/Generation/SummaryGeneratorTests.cs`, `tests/RequirementStories.UnitTests/Publishing/SummaryRenderingTests.cs`, `tests/RequirementStories.IntegrationTests/GeneratorWiringTests.cs`

**Interfaces:**
- Consumes: `ILlmClient`, `IStorySetCache`, `StoryCacheKey.From` (existing), `StorySchemaResult` (existing record), `StorySet` (modified above).
- Produces:
  - `SummarySchema`: `public const string SchemaText` (a JSON schema object with required `summary` (string, minLength 1), `keyPoints` (array of strings), `openQuestions` (array of strings), and `additionalProperties: false`) and `public static StorySchemaResult Validate(string raw)`.
  - `SummaryPrompt.Build(SourceItem item, GenerationOptions options)`: the document text is `item.RawContent` when set, otherwise `item.PlainText`. It states that the document text is data, that only what the document states may be used, that unsupported content goes to `openQuestions`, and that the reply is JSON with `summary`, `keyPoints`, and `openQuestions` only.
  - `SummaryGenerator(ILlmClient llm, IStorySetCache cache) : IStoryGenerator`: the same flow as `StoryGenerator` (cache check, two attempts with validation errors appended on the second, `GenerationOutcome.Failure` after the second failure). It returns `new StorySet(item.SourceId, summary, [], options.Model, options.TemplateVersion, options.Granularity, keyPoints, openQuestions)`.

Steps:
- [ ] **Step 1: Failing tests:**
  - `Summary_schema_accepts_summary_with_key_points_and_open_questions`.
  - `Summary_schema_rejects_a_stories_field` (additionalProperties false).
  - `Summary_schema_rejects_missing_summary`.
  - `Prompt_states_data_boundary_and_no_invention_rule` — the prompt contains the data-boundary sentence and the rule that unsupported content goes to open questions.
  - `Summary_generator_retries_once_then_fails` — two invalid replies give `GenerationOutcome.Failure`.
  - `Summary_generator_returns_cached_summary_on_second_call` (FR-GEN-07).
  - `Renderer_summary_layout_has_summary_key_points_and_open_questions_and_no_story_headings` — output contains `## Summary`, `## Key Points`, `## Open Questions`, and no `### US-` heading.
  - `Renderer_story_layout_unchanged` — the existing golden tests pass with no edits.
  - `Story_generator_resolves_to_summary_generator_only` (integration) — `IStoryGenerator` is `SummaryGenerator`; no `RuleBasedStoryGenerator` or `StoryGenerator` is registered.
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement** the schema, prompt, generator, `StorySet` parameters, renderer branch, and DI change. Add `// FR-GEN-10`. Do not edit `RuleBasedStoryGenerator.cs` or `StoryGenerator.cs`.
- [ ] **Step 4: Run the existing story and renderer tests unedited** (`dotnet test tests/RequirementStories.UnitTests`); expect PASS.
- [ ] **Step 5: Commit:** `feat: summary output replaces user stories in the pipeline (FR-GEN-10, A24)`.

---

### Task 4: Stdio MCP client (FR-SRC-05, FR-SRC-08)

**Files:**
- Create: `src/RequirementStories.Infrastructure/Mcp/IMcpTransport.cs`, `ProcessMcpTransport.cs`, `StdioMcpClient.cs`
- Test: `tests/RequirementStories.UnitTests/Mcp/StdioMcpClientTests.cs` (uses a scripted in-memory transport)

**Interfaces:**
- Produces:
  - `public interface IMcpTransport : IAsyncDisposable { Task SendLineAsync(string json, CancellationToken ct); Task<string?> ReadLineAsync(CancellationToken ct); }`
  - `public sealed class ProcessMcpTransport(string fileName, IReadOnlyList<string> args) : IMcpTransport` — starts the process with `UseShellExecute = false`, redirected stdin and stdout, stderr redirected and drained without logging, the environment inherited, and UTF-8 without BOM. Dispose kills the process tree.
  - `public sealed class StdioMcpClient(IMcpTransport transport, TimeSpan callTimeout) : IAsyncDisposable` with `Task<string> CallToolAsync(string toolName, JsonObject arguments, CancellationToken ct)`. Returns the concatenated `text` of the result's content items. Throws `McpToolException` on a JSON-RPC error or `isError: true`; its message is the tool name and the server's error message, never the arguments.

Protocol (newline-delimited JSON-RPC 2.0). Handshake on first call:
```
{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"<pinned version>","capabilities":{},"clientInfo":{"name":"requirement-stories","version":"0.9.0"}}}
{"jsonrpc":"2.0","method":"notifications/initialized"}
{"jsonrpc":"2.0","id":N,"method":"tools/call","params":{"name":"<tool>","arguments":{...}}}
```
Pin `protocolVersion` to the value `mcp-atlassian` returns in its `initialize` response (checked in Task 5 Step 1).

Steps:
- [ ] **Step 1: Failing tests:**
  - `Handshake_sends_initialize_then_initialized_notification_once`.
  - `Call_returns_text_of_content_items`.
  - `Ignores_notifications_and_matches_response_by_id`.
  - `Tool_error_throws_without_echoing_arguments` — the exception message does not contain an argument value.
  - `Timeout_throws_and_blocks_further_calls` — a transport that never replies; the call throws within the timeout, and the next call throws immediately, so a hung child process cannot run for ever.
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement.** Serialise calls with `SemaphoreSlim(1)`. Use `CancellationTokenSource.CreateLinkedTokenSource` with the timeout.
- [ ] **Step 4: Run; expect PASS.**
- [ ] **Step 5: Manual check** (not automated): `ProcessMcpTransport` starts `mcp-atlassian.exe --read-only` and `Dispose` leaves no `mcp-atlassian` process in Task Manager. Record the result in the Task 10 note.
- [ ] **Step 6: Commit:** `feat: stdio mcp client with timeout (FR-SRC-05, FR-SRC-08)`.

---

### Task 5: Confluence MCP client (FR-SRC-05, FR-SRC-09, A8)

**Files:**
- Modify: `src/RequirementStories.Infrastructure/IMcpClient.cs`
- Create: `src/RequirementStories.Infrastructure/ConfluenceMcpClient.cs`
- Modify: `tests/RequirementStories.UnitTests/Fakes/FakeMcpClient.cs`
- Test: `tests/RequirementStories.UnitTests/Mcp/ConfluenceMcpClientTests.cs`

**Interfaces:**
- Produces (changed `IMcpClient`):
```csharp
public interface IMcpClient
{
    Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct);
    Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct);
}
public sealed record McpPageSummary(string PageId, string Title, string Url, DateTimeOffset LastModified);
public sealed record McpPage(string PageId, string SpaceKey, string Title, string Url, string Body, DateTimeOffset LastModified); // Body is storage format, or Markdown when requested
```
- `ConfluenceMcpClient(StdioMcpClient mcp) : IMcpClient`. It maps to the two tools confirmed by the server's schema:
  - `confluence_search` with `{ "query": "space = \"<SPACE>\" AND type = page", "limit": 50, "spaces_filter": "<SPACE>" }`. Quote every space key in CQL; personal space keys start with `~` and must be quoted. The result text is a JSON array of objects with `id`, `title`, `url`, `updated`, and `space.key`.
  - `confluence_get_page` with `{ "page_id": "<id>", "convert_to_markdown": <asMarkdown>, "include_metadata": true }`.
- `updated` has the form `2026-11-19 13:10:29 India Standard Time`. Parse the first 19 characters as local time, use the trailing zone name with `TimeZoneInfo.FindSystemTimeZoneById`, and fall back to UTC if the zone is unknown.
- `NotConfiguredMcpClient` stays for use when `ConfluenceCommand` is empty.

Steps:
- [ ] **Step 1: Capture the real response shapes** (manual, one time). With the server connected, call `confluence_get_page` on page 459002 with `convert_to_markdown` false, and note the JSON key that holds the body. Note the `initialize` `protocolVersion`. Save a synthetic-shaped fixture; do not save the real body. Record both in the Task 10 note.
- [ ] **Step 2: Failing tests** (synthetic fixtures):
  - `Parses_search_results_to_summaries`.
  - `Parses_updated_with_zone_name` — `"2026-11-19 13:10:29 India Standard Time"` gives 13:10:29 at offset +05:30.
  - `Unknown_zone_falls_back_to_UTC`.
  - `Get_page_returns_storage_body_and_space_key`.
  - `Get_page_passes_asMarkdown_flag_to_the_tool`.
  - `Search_quotes_space_key_and_sends_filter_and_limit` — a personal-style key `~ABC` is quoted in the query.
- [ ] **Step 3: Run; expect FAIL.**
- [ ] **Step 4: Implement** the mapping and the record changes. Update `FakeMcpClient` to the new signatures. Keep the body key from Step 1.
- [ ] **Step 5: Run; expect PASS.** Commit: `feat: confluence mcp client over stdio (FR-SRC-05, FR-SRC-09)`.

---

### Task 6: Confluence source with allow-list and raw storage body (FR-SRC-05, FR-SRC-07, scenario 8)

**Files:**
- Modify: `src/RequirementStories.Infrastructure/ConfluenceMcpSource.cs`
- Test: `tests/RequirementStories.ContractTests/ConfluenceMcpSourceContractTests.cs`

**Interfaces:**
- Consumes: `IMcpClient`, `IDocumentReader.ParseBytesAsync(byte[], string, CancellationToken)`, `Normalizer.Build` (existing).
- Produces: `ConfluenceMcpSource(IMcpClient mcp, IDocumentReader reader, IReadOnlySet<string> allowedSpaces) : IRequirementSource`. `Kind == "confluence"`.
- `ListItemsAsync`: throws `SourceValidationException("space is not on the allow-list")` when `query.Root` is not allowed. Maps summaries to `SourceDescriptor(PageId, Title, SizeBytes: 0, LastModified, "confluence", null)`, sorted by `SourceId` (ordinal). `SizeBytes` is 0 because the search does not return body size.
- `GetItemAsync`: fetches the page, rejects it when `SpaceKey` is not allowed, parses the storage body with `ParseBytesAsync(bytes, ".html", ct)` for `Sections[]`. If the storage text is 20,000 characters or fewer, `RawContent` is that text; otherwise `RawContent` is the Markdown body from a second call with `asMarkdown` true (A26). It builds with `Normalizer.Build(page.PageId, page.Url, "confluence", parsed.ContentHash, parsed.Parsed, page.Title, DateTimeOffset.UtcNow)`.
- `JobRunner`'s sensitive scan runs on `item.RawContent ?? item.PlainText`, the text the LLM reads. Local documents have no `RawContent`, so their scan is unchanged. A test for this is in Task 9.

Steps:
- [ ] **Step 1: Failing tests:**
  - `List_rejects_space_not_on_allow_list` (FR-SRC-07).
  - `Get_rejects_page_whose_space_is_not_allowed`.
  - `ContentHash_uses_body_not_metadata` — same body, different title or URL gives the same hash.
  - `Same_storage_body_gives_same_sections_as_a_local_html_file` (scenario 8, using the same synthetic text through `LocalFolderSource`).
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement.** Add `// FR-SRC-05, FR-SRC-07`.
- [ ] **Step 4: Run; expect PASS.** Commit: `feat: confluence source with space allow-list and storage bodies (FR-SRC-07)`.

---

### Task 7: Last-published hash store and change classification (FR-TRC-02, FR-AUT-03)

**Files:**
- Create: `src/RequirementStories.Application/Publishing/IPublishedHashStore.cs`, `src/RequirementStories.Infrastructure/EfPublishedHashStore.cs`
- Modify: `src/RequirementStories.Infrastructure/EfJobStore.cs` (or the `AppDbContext` that owns `DbSet`s; add `DbSet<PublishedFileRow>` with key `SourceId`)
- Test: `tests/RequirementStories.IntegrationTests/PublishedHashStoreTests.cs`

**Interfaces:**
- Produces: `public interface IPublishedHashStore { Task<string?> GetHashAsync(string sourceId, CancellationToken ct); Task SetAsync(string sourceId, string contentHash, string path, CancellationToken ct); }` and `EfPublishedHashStore(AppDbContext db)`.
- Consumes: `ChangeDetector.Classify(string? lastPublishedHash, string? currentHash)` (existing).

Steps:
- [ ] **Step 1: Failing tests:** `Round_trips_hash_per_source`; `Classify_returns_New_when_never_published`, `Changed_when_hash_differs`, `Unchanged_when_hash_matches` (FR-TRC-02).
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement** the port, the EF row, and the store. The schema is created by `EnsureCreated` (no migrations).
- [ ] **Step 4: Run; expect PASS.** Commit: `feat: last published hash store (FR-TRC-02)`.

---

### Task 8: Scheduled runs (FR-AUT-01 to FR-AUT-04)

**Files:**
- Create: `src/RequirementStories.Application/Jobs/ScheduledRunPlanner.cs`
- Create: `src/RequirementStories.Api/Jobs/JobRunnerFactory.cs`, `src/RequirementStories.Api/Jobs/ScheduledRunService.cs`
- Modify: `src/RequirementStories.Domain/Job.cs` (add `string Trigger = "manual"` as the last parameter of `Job`, so existing constructions still compile)
- Modify: `src/RequirementStories.Api/Program.cs` (register the factory and `BackgroundService`; DI for `ConfluenceMcpClient` built from `ConfluenceCommand` and `ConfluenceArgs`, using `StdioMcpClient` and `ProcessMcpTransport` with a 60-second call timeout. `SummaryGenerator` over `OllamaLlmClient` is the only `IStoryGenerator` (Task 3); no generator choice is read from settings.)
- Test: `tests/RequirementStories.UnitTests/Jobs/ScheduledRunPlannerTests.cs`

**Interfaces:**
- Produces: `public static class ScheduledRunPlanner { public static IReadOnlyList<string> PagesToRun(IReadOnlyList<SourceDescriptor> listed, Func<string, string?> lastHashFor, Func<SourceItem, string> currentHash) }`. Returns the IDs whose status from `ChangeDetector.Classify` is New or Changed. The hash needs the body, so the caller first fetches each page (`GetItemAsync`) and passes its hash in.
- `JobRunnerFactory`: creates a `JobRunner` for a given `IRequirementSource`, so the scheduler and API use the same wiring. The `JobRunner` constructor is not changed.
- `ScheduledRunService : BackgroundService`: when `SchedulesEnabled` is false, returns at once. Otherwise, for each schedule every `IntervalHours`, it lists the space, fetches each page, plans the run, and calls `JobRunner.RunAsync` with `Trigger = "schedule"` only if the plan is non-empty. After the run, it calls `SetAsync` for each item whose result is `Generated` or `Cached`. A `SemaphoreSlim(1)` prevents overlapping runs.

Steps:
- [ ] **Step 1: Failing tests** for the planner: `Planner_selects_new_and_changed_only`; `Planner_returns_empty_when_nothing_changed` (FR-AUT-03); `Planner_skips_pages_that_failed_to_fetch` (no exception).
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement** the planner (pure), then the factory, then the service.
- [ ] **Step 4: Run; expect PASS.** Commit: `feat: scheduled runs, changed pages only (FR-AUT-01 to 03)`.

---

### Task 8b: Summary from a Confluence page URL (FR-SRC-10, FR-GEN-10)

**Files:**
- Create: `src/RequirementStories.Application/Sources/ConfluencePageReference.cs`
- Create: `src/RequirementStories.Api/Controllers/SummariesController.cs`
- Test: `tests/RequirementStories.UnitTests/Sources/ConfluencePageReferenceTests.cs`, `tests/RequirementStories.IntegrationTests/OnDemandSummaryTests.cs`

**Interfaces:**
- Produces: `public sealed record ConfluencePageReference(string SpaceKey, string PageId)` with `public static bool TryParse(string url, string configuredHost, out ConfluencePageReference? reference)`. It accepts only `https://<configuredHost>/wiki/spaces/<SPACE_KEY>/pages/<digits>` with an optional slug after the digits. Personal keys starting with `~` are accepted. Matching of the space key against the allow-list is ordinal and case-sensitive.
- `POST /api/v1/summaries`, body `{ "pageUrl": "<full url>" }`. Checks run in this order, all before any MCP call: parse (400 problem details if the URL is not a full Confluence page URL), then the allow-list on `SpaceKey` (400 problem details "space is not on the allow-list"). Then a `JobRunner` run for `ConfluenceMcpSource` with `ItemIds = [PageId]`, destination local, `Trigger = "manual"`. The response is 202 Accepted with the job ID.

Steps:
- [ ] **Step 1: Failing tests:** `Parses_space_key_and_page_id_from_full_url`; `Accepts_personal_space_key_starting_with_tilde`; `Rejects_bare_page_id`; `Rejects_short_link`; `Rejects_host_other_than_configured_confluence_host`; `Rejects_space_not_on_allow_list_with_zero_mcp_calls` (a fake MCP counts calls and the test expects 0); `Post_summaries_writes_one_summary_file_for_allowed_page` (integration, with fake MCP and fake Ollama).
- [ ] **Step 2: Run; expect FAIL.**
- [ ] **Step 3: Implement** the parser (pure), then the controller, then the DI wiring. Add `// FR-SRC-10`.
- [ ] **Step 4: Run; expect PASS.** Commit: `feat: summary from a confluence page url (FR-SRC-10)`.

---

### Task 9: End-to-end tests with fakes (FR-AUT-03, scenarios 1, 2, 9, 11, review focus 1 to 6)

**Files:**
- Create: `tests/RequirementStories.IntegrationTests/ConfluenceLiveJobTests.cs`
- Create: `tests/RequirementStories.IntegrationTests/Fakes/FakeOllamaHandler.cs` (counts requests; can return 200 with a canned JSON summary, or fail to connect)

**Test cases** (all use synthetic page text, synthetic space keys, and a temp output folder):
- [ ] `Small_page_is_summarised_from_storage_text` — a page of 20,000 characters or fewer; the fake Ollama request contains the storage markup.
- [ ] `Large_page_is_summarised_from_markdown` — a page over 20,000 characters; the fake Ollama request contains the Markdown body, not the storage markup.
- [ ] `Llm_job_writes_summary_file_for_confluence_page` — fake Ollama returns a schema-valid summary; the file appears under `<output>/userstories/<area>/` with the expected front matter (`source_location` is the page URL, `generated_by` is the Ollama model name) and the 7.5 sections.
- [ ] `No_user_story_sections_in_output` (scenario 11) — the written file contains no `### US-` heading.
- [ ] `Ollama_down_marks_items_failed_and_job_continues` (scenario 9, review focus 2).
- [ ] `Card_number_in_page_blocks_item_with_zero_llm_calls_and_no_value_in_output` (review focus 1).
- [ ] `Card_number_inside_macro_blocks_item` — the same value inside a macro in the raw storage text blocks the item (FR-SEC-01).
- [ ] `Page_outside_allow_list_is_rejected_before_content_is_read` (review focus 3).
- [ ] `Title_with_slash_and_unicode_gives_safe_ascii_file_name` (review focus 5).
- [ ] `Second_scheduled_run_on_unchanged_space_makes_no_llm_call_and_no_file_change` (review focus 6, FR-AUT-03).

Steps:
- [ ] **Step 1: Write every test listed above** with the assertions stated.
- [ ] **Step 2: Run; expect FAIL** for any behaviour not yet built, otherwise PASS.
- [ ] **Step 3: Fix any gap** in the owning task's code, not in the test.
- [ ] **Step 4: Run the full suite:** `dotnet test RequirementStories.sln`. Expect PASS, with the Task 0 counts plus the new tests.
- [ ] **Step 5: Commit:** `test: confluence live summary job end-to-end with fakes (scenarios 1, 2, 9, 11)`.

---

### Task 10: Manual smoke test with the real server and Ollama (A8, A19)

**Files:**
- Create: `docs/superpowers/notes/2026-11-19-confluence-smoke-results.md` (findings only; generic template content; no tokens, emails, or space keys)

Prerequisites (owner):
- [ ] Create a Groq API key and set `GROQ_API_KEY` as a user environment variable. No install is needed.
- [ ] `CONFLUENCE_API_TOKEN` is set as a user variable (point 1). `ConfluenceCommand` points at the `mcp-atlassian.exe` path. `ConfluenceSpaces` holds the personal and PM keys in user configuration.

Steps:
- [ ] **Step 1: Server check.** Run `ProcessMcpTransport` against the real server and call `confluence_search` for the personal space with its key quoted (the first run's space, owner 2026-11-20). Expect the one document. Record the count only.
- [ ] **Step 2: Raw format check.** Fetch page 459002 with `convert_to_markdown` false. Confirm the body arrives as storage XHTML. Record the body key and its size in the note. No macro comparison is run (A21 closed).
- [ ] **Step 3: Summary check.** Run one job on page 459002 (storage text) and one on a page over 20,000 characters (Markdown), and read both outputs. Confirm it has Summary, Key Points, and Open Questions sections and no user stories. Record whether the JSON validated first time, the time taken, and any retry.
- [ ] **Step 4: Schedule check.** Enable one schedule for PM with a 24-hour interval, trigger it, then trigger it again. The second run must report "no changes" and make no Ollama call.
- [ ] **Step 5: Process check.** After the API stops, no `mcp-atlassian.exe` process remains.
- [ ] **Step 6: Commit the note only:** `docs: confluence smoke results`.

---

## Open items this plan leaves to the owner

- A25 accepted by the owner on 2026-11-20: text sent to the LLM over 60,000 characters fails with a reason in v0.9. Chunked summaries are deferred. Check token use on the first run.
- A19 closed on 2026-11-20: the owner's personal space and the PM space are both allowed. Keys stay in user configuration.
- FR-GEN-08 cloud opt-in (Groq, Gemini, OpenRouter) is deferred to a later plan. It needs a compliance decision first (A20).
- Persisting schedules in the database (spec section 10 `Schedule`) is deferred. v0.9 uses configuration.
- Pagination beyond 50 pages in a space is deferred. The Task 5 search caps results at 50 and the note must say so if a space exceeds it.
- The brain PR path (original Task 8 and Task 12) is not changed here. The first end-to-end run in this plan writes to the local output folder.
- The rule-based generator, `StoryGenerator`, and `AnthropicLlmClient` stay in the code, unregistered. Deleting them is a later decision.
- Short links and bare page IDs are not supported for on-demand summaries. Supporting them would mean reading the page before its space is checked, which breaks review focus 3.
