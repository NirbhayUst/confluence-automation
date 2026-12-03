# Generate From All Three: Implementation Plan

> Status: approved by the owner on 2026-12-01 (design approved earlier the same day). Implementation follows.

**Goal:** A "Generate from all three" button on each Confluence page row. One click produces three requirement documents for that page, one each from the Superpowers brainstorming skill, the SpecKit specify and clarify skills, and a plain Claude run. Each is saved under `brain/userstories/general/<generator>/`.

**Architecture:** The API runs three headless Claude Code calls (`claude -p`), one after another, in the background. The page text comes from the existing Confluence MCP source. Each output must contain the 14 template headings or it is recorded as failed. The button polls a run-status endpoint.

**Tech Stack:** .NET 10 (API, Application, Infrastructure, xUnit tests), Angular 20, Claude Code 2.1.x (headless, logged in), SpecKit (`specify-cli`, installed in the repo).

## Global Constraints

- Only Claude Code login is used. No API key is read for these runs.
- Claude Code runs with write and shell tools disabled. The app writes the files, not the model.
- The binary path is configuration `App:ClaudeCodePath`, default `claude`.
- Nothing is committed or published.
- Page text goes to Anthropic through Claude Code. This needs compliance sign-off (A20) before use on real pages.

## Review Focus

- A model output with the 14 headings missing, or with headings out of order, must fail, not be saved.
- A run that times out must record a failure, not hang the page.
- A partial failure must still save the other two outputs.
- The page title, not "Context", is used for the file name slug.

## Tasks

### Task 1: Template and validator (Application)
**Files:** Create `src/RequirementStories.Application/Generation/RequirementDocTemplate.cs`; test `tests/RequirementStories.UnitTests/RequirementDocTemplateTests.cs`.
**Interfaces:** Produces `RequirementDocTemplate.Headings` (IReadOnlyList<string>, the 14 section names in order) and `RequirementDocTemplate.Validate(string markdown) -> IReadOnlyList<string>` (empty when valid).
- [ ] Test: a document with all 14 headings in order validates to empty; one missing heading, or two swapped, returns a non-empty error list.
- [ ] Implement the headings and check: each heading must appear as a `## ` line, in order.

### Task 2: Prompts (Application)
**Files:** Create `src/RequirementStories.Application/Generation/RequirementDocPrompts.cs`; test `tests/RequirementStories.UnitTests/RequirementDocPromptsTests.cs`.
**Interfaces:** Consumes Task 1. Produces `RequirementDocPrompts.Build(string generator, string pageTitle, string sourceUrl, string sourceText) -> string` where generator is `superpowers`, `speckit` or `claude`.
- [ ] Test: each prompt contains the source text, the sourceUrl and the 14 headings; superpowers mentions `superpowers:brainstorming`; speckit mentions `speckit-specify` and `speckit-clarify`; each says the model cannot ask questions and must record its own decisions.
- [ ] Implement the three builders from one shared template text.

### Task 3: Headless runner (Infrastructure)
**Files:** Create `src/RequirementStories.Application/Generation/IHeadlessAgent.cs` (interface: `Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct)`); create `src/RequirementStories.Infrastructure/Headless/ClaudeCodeAgent.cs`; test `tests/RequirementStories.UnitTests/ClaudeCodeAgentArgsTests.cs`.
**Interfaces:** `HeadlessResult(bool Ok, string Text, string? Reason)`. `ClaudeCodeAgent(string exePath, string workingDirectory, TimeSpan timeout)`.
- [ ] Test: the argument list contains `-p`, `--output-format text`, and `--disallowedTools` listing Bash, Edit, Write, NotebookEdit; the prompt is written to stdin, not argv.
- [ ] Implement: start the process, write the prompt to stdin, read stdout, enforce the timeout by killing the process, map a non-zero exit to a failed result with a reason.

### Task 4: Orchestrator (Application)
**Files:** Create `src/RequirementStories.Application/Generation/RequirementDocRun.cs`; test `tests/RequirementStories.UnitTests/RequirementDocRunTests.cs`.
**Interfaces:** Consumes Tasks 1-3. Produces `RequirementDocRun.ExecuteAsync(string pageTitle, string sourceUrl, string sourceText, string outputFolder, IHeadlessAgent agent, CancellationToken ct) -> IReadOnlyList<GeneratorResult>`, where `GeneratorResult(string Generator, bool Saved, string? Path, string? Reason)`.
- [ ] Test with a fake agent: all three valid, all three saved; one agent returns invalid headings, that one is not saved and the other two are; the file name is `<slug>-requirements.md` under `<outputFolder>/<generator>/`.
- [ ] Implement: loop the three generators in order, validate, write files, catch exceptions per generator.

### Task 5: API endpoints (Api)
**Files:** Create `src/RequirementStories.Api/Controllers/RequirementDocsController.cs`, `src/RequirementStories.Api/RequirementDocs/RequirementDocRunStore.cs`; modify `src/RequirementStories.Api/Program.cs`, `src/RequirementStories.Api/Settings/AppSettings.cs` (add `ClaudeCodePath`, default `claude`).
**Interfaces:** `POST /api/v1/requirement-docs` with `{ pageUrl }` returns 202 with `{ runId }`. `GET /api/v1/requirement-docs/{runId}` returns `{ status, results: [{ generator, saved, path, reason }] }`.
- [ ] Reuse the page URL checks from `SummariesController` (host, allow-listed space, page-in-space) before any MCP call.
- [ ] Start the run in the background, not awaited by the request. Store status in memory.
- [ ] Test: a bad URL returns 400, and an unknown runId returns 404.

### Task 6: Frontend (web)
**Files:** Modify `web/src/app/core/api.service.ts`, `web/src/app/core/models.ts`, `web/src/app/features/sources/sources.component.ts`, `sources.component.html`.
**Interfaces:** `api.generateAllThree(pageUrl)` and `api.getRun(runId)`.
- [ ] Add a "Generate from all three" button beside Summarise on each page row.
- [ ] Poll the run every 5 seconds until it finishes, then show each generator's result (saved path or reason).
- [ ] Test: the existing spec suite passes (`npm test`).

### Task 7: Verify
- [ ] `dotnet build RequirementStories.sln` succeeds.
- [ ] `dotnet test RequirementStories.sln` passes, or failures are reported as they are.
- [ ] `npm run build` in `web/` succeeds.
- [ ] Manual check with a real page is deferred until the owner confirms the A20 compliance sign-off.
