# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

Backend (.NET 10, SDK pinned in `global.json`, tests use Microsoft.Testing.Platform):

- Build: `dotnet build RequirementStories.sln`
- Run API: `dotnet run --project src/RequirementStories.Api` (listens on http://localhost:5077, see `Properties/launchSettings.json`)
- All tests: `dotnet test RequirementStories.sln`
- One test project: `dotnet test tests/RequirementStories.UnitTests`
- One test class or method: `dotnet test tests/RequirementStories.UnitTests --filter "FullyQualifiedName~ProjectReferenceRulesTests"`

Frontend (Angular 20, in `web/`):

- Install: `npm install` (run inside `web/`)
- Dev server: `npm start` (http://localhost:4200). It proxies `/api` and `/health` to the API on 5077 via `web/proxy.conf.json`. Start the API first.
- Build: `npm run build`
- Tests: `npm test` (`ng test`; specs are `*.spec.ts`, e.g. `src/app/core/api.service.spec.ts`)

Environment variables (secrets are read only from the environment, never from appsettings):

- `ANTHROPIC_API_KEY`: used only by the LLM client, which is not currently registered (see below)
- `GITHUB_TOKEN`: needed for `brain` destination publishing (PRs)

## Architecture

The spec is `SPEC-requirements-to-user-stories.md`. Code comments cite its IDs (FR-*, NFR-*, A*, SPEC 7.x), so grep the spec when a comment references one.

**Pipeline.** Requirement documents (`.docx`, `.pdf`, `.md`, `.txt`, `.html`) are turned into Markdown user stories:

`IRequirementSource` (local folder today) -> `IDocumentReader` / parsers (`RequirementStories.Parsing`) -> `ISensitiveDataScanner` -> `IStoryGenerator` -> `IMarkdownRenderer` -> either `IOutputWriter` (destination `Local`) or `IBrainPublisher` via `IGitHubClient` (destination `Brain`, one branch and PR per source document).

This orchestration lives in `JobRunner` (`src/RequirementStories.Application/Jobs/JobRunner.cs`). Key behaviours:

- Items are independent. A parse failure, a sensitive-data block, or a generation failure is recorded as a per-item result and the job continues.
- A blocked document keeps only its type and location. The matched text is dropped and must never be logged, returned, or shown.
- A job with zero generated story sets is marked Failed. Publish errors mark the job Failed with a generic reason.
- Cancellation is honoured only while Queued or Generating (`JobStatusTransitions`).

**Generation.** The registered generator is `RuleBasedStoryGenerator`, which is offline and deterministic. `AnthropicLlmClient` and `StoryGenerator` exist but are not wired in `Program.cs`. `ConfluenceMcpSource` implements `IRequirementSource` but is also unregistered (Phase 2).

**Layering.** Project references are the dependency rules: Domain <- Application <- (Parsing, Infrastructure) <- Api. `tests/RequirementStories.UnitTests/ProjectReferenceRulesTests.cs` fails if a project references something outside this map. Keep Application free of infrastructure concerns; put HTTP, EF, file IO, and parsers behind its interfaces.

**Composition root.** All DI wiring is in `src/RequirementStories.Api/Program.cs`. `JobRunner` is scoped and built manually. `IStorySetCache` is an in-memory cache.

**Settings.** The `App` section of `appsettings*.json` maps to `AppSettings`. `RuntimeSettings` wraps it as a singleton. Changes made through `PUT /api/v1/settings` last only for the process lifetime (in-memory, not persisted). Relative paths such as `brain/requirements` resolve against the repository root, which is the nearest folder containing a `.sln` (`Settings/RepoRoot.cs`). `AllowedRoots` restricts which folders can be registered as sources.

**Persistence.** SQLite file `requirement-stories.db` via EF Core (`AppDbContext`, `EfJobStore`). Schema is created with `EnsureCreated`, not migrations. On startup, jobs left in flight by a previous run are marked Failed ("interrupted by restart").

**Brain output.** `brain/` holds the team's knowledge base. Generated stories go under `brain/userstories/`. Publishing never writes to `main` directly. It opens one PR per document (FR-GH-03). Do not add code paths that commit to the default branch.

**Tests.** `UnitTests` covers application logic with fakes in `Fakes/`. `IntegrationTests` covers parsers, stores, and the HTTP API. These use `WebApplicationFactory<Program>` (`Program` is exposed as `public partial class`). `ContractTests` checks the API shape and the MCP source against a fake MCP client. Golden-file comparisons live in `IntegrationTests/Golden/`.

**Frontend.** Angular app in `web/src/app/`. `core/api.service.ts` is the single HTTP client for `/api/v1/*`. Feature screens are in `features/` (sources, jobs, settings), and shared models are in `core/models.ts`. CORS on the API allows only `http://localhost:4200`.
