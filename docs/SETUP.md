# Setup guide

This guide takes you from a clean machine to a first successful run of the pipeline. The pipeline reads a Confluence
root folder, consolidates it with Groq, and writes four spec files with the Superpower and SpecKit tools.

Follow the steps in order. Each step ends with a check you can run before moving on.

---

## 1. What the pipeline does

```
Confluence root folder (URL)
  -> collect: folders, child pages and attachments, recursively
     (pages labelled "superseded" or "archive" are skipped, with their children)
  -> scan: sensitive data (cards, SSN, PAN-like numbers). A document with a hit is blocked, not sent
  -> consolidate with Groq (Grok): functional.md and design.md
  -> Superpower: reads only those two files, writes Superpower/specs/spec.md
  -> SpecKit:    reads only those two files, writes SpecKit/spec.md
```

Output lands in `brain/userstories/general/<project>/`:

```
brain/userstories/general/<project>/
  functional.md
  design.md
  Superpower/specs/spec.md
  SpecKit/spec.md
```

`<project>` is the root folder's name, slugged (for example `CashPayment` becomes `cashpayment`).

| Part | Tech | Port | Purpose |
|---|---|---|---|
| API | .NET 10, ASP.NET Core, SQLite | `http://localhost:5077` | Accepts a job, runs it in the background, reports its status |
| Groq | Cloud, OpenAI-compatible API | none | Consolidates the documents. Needs `GROQ_API_KEY` |
| mcp-atlassian | Python tool, run as a child process | none | Reads Confluence (read-only). Needs the Confluence variables |
| Claude Code CLI | `claude` command | none | Runs Superpower and SpecKit headless. Uses your own login |
| Database | SQLite file `requirement-stories.db` | none | Stores job status. Created on first start |

---

## 2. Prerequisites

| Tool | Version | Check | Install |
|---|---|---|---|
| Git | any | `git --version` | https://git-scm.com |
| .NET SDK | **10.0.x** | `dotnet --list-sdks` | https://dotnet.microsoft.com/download/dotnet/10.0 |
| Python | 3.10 or newer, with `pip` | `python --version` | https://www.python.org |
| mcp-atlassian | **0.24.6** | `mcp-atlassian --help` | `pip install mcp-atlassian==0.24.6` |
| Claude Code CLI | any recent | `claude --version` | https://claude.com/claude-code |
| Groq API key | — | — | https://console.groq.com |
| Confluence API token | — | — | https://id.atlassian.com/manage-profile/security/api-tokens |

Check the .NET SDK is the 10.x line:

```powershell
dotnet --list-sdks
# Expect a line starting with 10.0.
```

Install the Python tool, then check where it was installed:

```powershell
pip install mcp-atlassian==0.24.6
(Get-Command mcp-atlassian).Source
# Example: C:\Python313\Scripts\mcp-atlassian.exe
```

Keep that path. You will put it in `appsettings.json` (section 5).

---

## 3. Log in to Claude Code

Superpower and SpecKit run through your own Claude Code login. The API does not hold an Anthropic key.

```powershell
claude
# Complete the login in the browser when asked, then exit.
```

Check the CLI is on PATH:

```powershell
(Get-Command claude).Source
# Example: C:\Users\<you>\.local\bin\claude.exe
```

If the command is not found, set the full path in section 5 (`App:ClaudeCodePath`).

---

## 4. Get the code and check it builds

```powershell
git clone <repository-url> confluence-automation
cd confluence-automation
dotnet build RequirementStories.sln
dotnet test --solution RequirementStories.sln
```

Use `--solution` with `dotnet test`. On the .NET 10 SDK, `dotnet test RequirementStories.sln` is rejected.

Expected: the build has 0 errors, and all tests pass (100 at the last run).

If the build fails with `MSB3027` or `MSB3021` ("file is locked by RequirementStories.Api"), a running API is holding the
DLLs. Stop it (Ctrl+C in its terminal) and build again.

**Run every command from the repository root** (the folder with `RequirementStories.sln`). The output folder and the
database path are relative to where the API starts.

---

## 5. Set secrets and configuration

### 5.1 Environment variables (secrets)

Secrets are read only from environment variables. Never put them in `appsettings.json` or commit them.

| Variable | Read by | Used for |
|---|---|---|
| `GROQ_API_KEY` | the API | Consolidation with Groq. Without it the job fails at that step |
| `CONFLUENCE_URL` | mcp-atlassian | Your site, for example `https://your-site.atlassian.net` |
| `CONFLUENCE_USERNAME` | mcp-atlassian | The email on your Atlassian account |
| `CONFLUENCE_API_TOKEN` | mcp-atlassian | The API token from section 2 |

Set them once for your user account:

```powershell
[Environment]::SetEnvironmentVariable('GROQ_API_KEY', '<your-groq-key>', 'User')
[Environment]::SetEnvironmentVariable('CONFLUENCE_URL', 'https://your-site.atlassian.net', 'User')
[Environment]::SetEnvironmentVariable('CONFLUENCE_USERNAME', '<your-email>', 'User')
[Environment]::SetEnvironmentVariable('CONFLUENCE_API_TOKEN', '<your-confluence-token>', 'User')
```

**Close and reopen every terminal and editor** after this. A process only sees variables that existed when it started.

Check in a new terminal (prints a number above 0 for each):

```powershell
$env:GROQ_API_KEY.Length
$env:CONFLUENCE_API_TOKEN.Length
```

### 5.2 Application settings

Settings live in `src/RequirementStories.Api/appsettings.json`, under `App`:

| Key | Meaning |
|---|---|
| `OutputRoot` | Output folder, relative to the repo root. Default `brain` |
| `Area` | Sub-folder under `userstories`. Default `general` |
| `PromptsFolder` | Prompt files, relative to the repo root. Default `prompts` |
| `TokenBudgetChars` | Characters of source text per Groq request. Larger folders are split into batches. Default `5000`. Groq allows 8,000 tokens per minute on this model, counting input and output together (the output cap is 3,000 tokens). Larger values cause `413` errors |
| `LlmBaseUrl` | Groq endpoint. Must be `https` |
| `LlmModel` | Groq model. Default `openai/gpt-oss-120b` |
| `LlmApiKeyVariable` | Name of the variable holding the Groq key. Default `GROQ_API_KEY` |
| `ClaudeCodePath` | Claude CLI command or full path |
| `ConfluenceCommand` | Full path to `mcp-atlassian` (section 2). Empty means Confluence is disabled |
| `ConfluenceArgs` | Arguments for it. Keep `["--read-only"]` |
| `ConfluenceHost` | Your site host, for example `your-site.atlassian.net`. Root URLs on any other host are rejected |
| `ConfluenceSpaces` | Allow-list of space keys. Root URLs in other spaces are rejected |
| `DatabasePath` | SQLite file for job status |

Set the values that are specific to you in `appsettings.json`. `ConfluenceSpaces` holds a placeholder in git, so set it
through an environment variable (below):

```json
"App": {
  "ClaudeCodePath": "C:\\Users\\<you>\\.local\\bin\\claude.exe",
  "ConfluenceCommand": "C:\\Python313\\Scripts\\mcp-atlassian.exe",
  "ConfluenceHost": "your-site.atlassian.net",
  "ConfluenceSpaces": [ "<space-key>" ]
}
```

The space key is in the Confluence URL after `/wiki/spaces/`. A personal space starts with `~`.

**Set the space allow-list with an environment variable, not in the file.** Environment variables override
`appsettings.json` by key. Use a double underscore for nesting and for list items:

```powershell
[Environment]::SetEnvironmentVariable('App__ConfluenceSpaces__0', '<space-key>', 'User')
```

Close and reopen the terminal, then start the API. The placeholder `<space-key>` is not a real space, so a job with
the placeholder in place is rejected with "space is not on the allow-list". That is the intended failure.

---

## 6. Start the API

From the repository root:

```powershell
dotnet run --project src/RequirementStories.Api --launch-profile http
```

Leave this terminal open. On first start the API creates `requirement-stories.db` and marks any job left running by an
earlier process as `Failed` ("interrupted by restart").

Check in a second terminal:

```powershell
curl.exe http://localhost:5077/health
# Expect: {"status":"Healthy"}
```

If port 5077 is taken, stop the other process. The port is set in `src/RequirementStories.Api/Properties/launchSettings.json`.

---

## 7. Run the pipeline

Copy the URL of the Confluence root folder from your browser. It looks like:

```
https://your-site.atlassian.net/wiki/spaces/<space-key>/folder/<folder-id>/<Name>
```

Start a job (PowerShell):

```powershell
$body = '{"folderUrl":"https://your-site.atlassian.net/wiki/spaces/<space-key>/folder/<folder-id>/<Name>"}'
Invoke-RestMethod -Method Post -Uri http://localhost:5077/api/v1/pipeline -ContentType 'application/json' -Body $body
```

The response is `202 Accepted` with an `id` and `status: Queued`. The job runs in the background.

Check progress with the `id`:

```powershell
Invoke-RestMethod http://localhost:5077/api/v1/pipeline/<id>
```

Statuses, in order: `Queued`, `Parsing`, `Generating`, `Publishing`, then `Published` or `Failed`. A failed job has a
`failureReason`. Each document or spec has an entry in `items`, with `Generated`, `Blocked` or `Failed`.

A full run takes several minutes. Most of that is the two Claude runs, which allow up to 15 minutes each.

When the job is `Published`, the four files are in `brain/userstories/general/<project>/`.

### What the request checks

| Response | Meaning |
|---|---|
| `400` "a Confluence root folder URL is required" | Missing `folderUrl` |
| `400` "the Confluence host is not configured" | `App:ConfluenceHost` is empty. Set it (section 5.2) |
| `400` "a full Confluence folder or page URL on the configured host is required" | The URL is malformed or on another host |
| `400` "space is not on the allow-list" | The space is not in `App:ConfluenceSpaces` |
| `404` "no job with this id" | No job with that id (GET) |

---

## 8. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Job `Failed`: "consolidation with Grok failed (HttpRequestException)" | Groq returned an error after retries. Usually `413` (request too large for the tokens-per-minute limit). Lower `App:TokenBudgetChars`. Otherwise check `GROQ_API_KEY` is set in this terminal's environment |
| Job `Failed`: "consolidation with Grok failed (...)" with another type | Read the type in brackets and check the API window for the error |
| Job `Failed`: "did not return functional.md and design.md in the required format" | The model reply lacked the markers. Re-run the job. If it repeats, check `prompts/setup.md` |
| Job `Failed`: "no documents could be read" | The folder has no readable documents, or every page was skipped (superseded or archive label) |
| Items `Blocked` | Sensitive data was found. The item was not sent to Groq. Its reason is in `errorMessage` |
| Confluence calls fail | Check the four Confluence variables, that `ConfluenceCommand` points to `mcp-atlassian.exe`, and that the space is in the allow-list |
| Spec run fails immediately | `claude` is not on PATH or you are not logged in. Set `App:ClaudeCodePath` (section 5.2) and run `claude` once |
| `MSB3027` or `MSB3021` when building | A running API holds the DLLs. Stop it and build again |
| Variable set but not seen | The terminal was opened before the variable was set. Open a new terminal |

---

## 9. Limits

- A folder listing returns at most 50 children. A folder with more is reported as an error, not silently cut short.
- Readable attachments are `.docx`, `.pdf`, `.html`, `.md` and `.txt`, up to 25 MB each.
- Pages labelled `superseded` or `archive` are skipped with everything under them.
- The Claude runs have a 15-minute timeout each.
- Settings changed through the API last only until the API stops. Change `appsettings.json` or environment variables for lasting changes.

---

## 10. Prompts

The prompts in `prompts/` are the rules each step follows:

| File | Used by | Purpose |
|---|---|---|
| `constitution.md` | Groq | Project principles |
| `setup.md` | Groq | The required output format and marker lines |
| `security.md` | Groq | What must never appear in output |
| `grok.md` | Groq | The sections of `functional.md` and `design.md` |
| `superpower.md` | Superpower | Overrides the interactive brainstorming step so the run is non-interactive |
| `speckit.md` | SpecKit | Restricts output to `spec.md` and marks open points with `[NEEDS CLARIFICATION]` |

Edit a prompt, then start a new job. Prompts are read on every job, so no restart is needed.

---

## 11. Run the tests

```powershell
dotnet test --solution RequirementStories.sln
```

The suite has three projects: `UnitTests`, `IntegrationTests` and `ContractTests`. The contract tests run the real
`POST` and `GET` endpoints without network access.
