# Confluence smoke results (Task 10, partial)

Date: 2026-11-20. No tokens, emails, or space keys are recorded here.

## Verified on this machine

- **Server reachable.** The Confluence MCP server (mcp-atlassian) answered search and page reads in this session. The PM space returned pages.
- **Raw format check (plan step 2).** Page 459002 fetched with `convert_to_markdown` false. The body is at `metadata.content.value` and `metadata.content.format` is `storage`. The space key is at `metadata.space.key`.
- **Protocol version.** The installed server library reports `2025-11-25` as its latest revision; the client is pinned to it.
- **Build and tests.** `dotnet test --solution RequirementStories.sln`: 148 passed, 0 failed, 1 skipped (a symlink test that needs Windows developer mode).

## Not yet verified (needs the owner)

- **Ollama is not installed here.** Steps 3 and 4 (summary job on a real page, second scheduled run with no Ollama call) need `ollama pull qwen3:8b` and a running Ollama.
- **Process check (plan step 5, and Task 4 step 5).** Stopping the API must leave no `mcp-atlassian.exe` process. Not run yet.
- **Token use.** The first real run should record input tokens for a storage page and for a Markdown page (A25).
