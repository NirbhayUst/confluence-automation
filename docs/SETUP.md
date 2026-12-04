# Developer setup guide

This guide gets a new developer from a blank machine to a running API, a running web UI, and a first successful
generation job. Follow the steps in order. Each step ends with a check you can run before moving on.

Written for: developers new to this repository who will run it on their own Windows (or macOS/Linux) machine.

---

## 1. What you are setting up

| Part | Tech | Port | Purpose |
|---|---|---|---|
| API | .NET 10, ASP.NET Core, SQLite | `http://localhost:5077` | Reads requirement documents, generates user stories, writes output |
| Web UI | Angular 20 (in `web/`) | `http://localhost:4200` | Screens for sources, jobs, settings. Calls the API through a dev proxy |
| Database | SQLite file `requirement-stories.db` | none | Created automatically on first API start |
| LLM | Groq (cloud, OpenAI-compatible API) | none | Writes the summaries and stories. Needs `GROQ_API_KEY` |
| GitHub | GitHub REST API | none | Only for the `Brain` destination (opens pull requests). Needs `GITHUB_TOKEN` |
| Confluence (optional) | `mcp-atlassian` run as a child process | none | Reads Confluence pages. Only if you configure it (section 8) |
| Claude Code CLI (optional) | `claude` command | none | Used by "Generate from all three". Only if you use that feature (section 9) |

The minimum you need to run the pipeline on local files is: .NET SDK, Node.js, and a `GROQ_API_KEY`.

---

## 2. Prerequisites

Install these first. Versions matter.

| Tool | Version | Check command | Install |
|---|---|---|---|
| Git | any recent | `git --version` | https://git-scm.com |
| .NET SDK | **10.0.x** (all projects target `net10.0`) | `dotnet --list-sdks` | https://dotnet.microsoft.com/download/dotnet/10.0 |
| Node.js | **22 LTS** recommended. Angular 20 needs **20.19+**, **22.12+** or **24+** | `node -v` | https://nodejs.org |
| npm | comes with Node | `npm -v` | (bundled with Node) |
| Groq API key | — | — | https://console.groq.com (free tier) |

Optional, only for the features in sections 8 and 9:

- Python 3.10+ and `pip` (or `uv`), for `mcp-atlassian`
- Claude Code CLI, logged in with your own account

Check the .NET SDK is the 10.x line:

```powershell
dotnet --list-sdks
# Expect a line starting with 10.0.
```

If you have no 10.x SDK, install it. The projects target `net10.0`, so a different major SDK is not the intended setup.

---

## 3. Get the code

```powershell
git clone <repository-url> confluence-automation
cd confluence-automation
git checkout main
```

Replace `<repository-url>` with the team's GitHub repository URL.

**Important: always run commands from the repository root** (the folder that contains `RequirementStories.sln`), unless a step says otherwise. The API reads `brain/` relative to the repo root, and it creates `requirement-stories.db` in the current folder when it starts.

---

## 4. Build and test the backend

From the repository root:

```powershell
dotnet restore RequirementStories.sln
dotnet build RequirementStories.sln
dotnet test RequirementStories.sln
```

Expected result: the build succeeds with 0 errors. The test run should pass, with one skipped test. The skipped test is a symlink test that needs Windows developer mode. It is expected to skip.

If `dotnet test` fails on a fresh clone, do not continue. Read the first failing test name and the message. It usually means the SDK version is wrong (section 2).

---

## 5. Set environment variables (secrets)

Secrets are read **only** from environment variables. They are never read from `appsettings*.json`, and they must never be committed.

| Variable | Required? | Used for |
|---|---|---|
| `GROQ_API_KEY` | **Yes**, for any generation job | LLM calls to Groq. Without it, each item fails with `GROQ_API_KEY is not set` |
| `GITHUB_TOKEN` | Only for the `Brain` destination | Opens pull requests on the repo in `App:GitHubRepo`. Needs permission to create branches and pull requests on that repo |
| `CONFLUENCE_URL`, `CONFLUENCE_USERNAME`, `CONFLUENCE_API_TOKEN` | Only with Confluence (section 8) | Read by the `mcp-atlassian` process, not by the API itself |
| `ANTHROPIC_API_KEY` | No | Read by the code, but the Anthropic client is not registered. You do not need it |

### Windows (PowerShell), persistent for your user account

Use your own key. Do not paste it into a shared document or chat.

```powershell
[Environment]::SetEnvironmentVariable('GROQ_API_KEY', '<your-groq-key>', 'User')
```

Then **close and reopen** every terminal and editor (VS Code, Visual Studio, Rider). Environment variables are read when a
process starts. A terminal opened before the change will not see the new value.

Check in a new terminal:

```powershell
$env:GROQ_API_KEY.Length   # prints a number greater than 0
```

### Windows (current terminal only, for a quick test)

```powershell
$env:GROQ_API_KEY = '<your-groq-key>'
```

### macOS / Linux (bash or zsh)

Add to `~/.zshrc` or `~/.bashrc`:

```bash
export GROQ_API_KEY='<your-groq-key>'
```

Then run `source ~/.zshrc` (or open a new terminal) and check with `echo ${#GROQ_API_KEY}`.

---

## 6. Configuration

Settings live in `src/RequirementStories.Api/appsettings.json` under the `App` section. The committed defaults are:

| Key | Default | Meaning |
|---|---|---|
| `App:AllowedRoots` | `["brain/requirements"]` | Folders the app may read requirement documents from. Relative to the repo root |
| `App:OutputRoot` | `"brain"` | Where output is written. Stories go under `brain/userstories/` |
| `App:Area` | `"general"` | Sub-folder for generated stories: `brain/userstories/general/` |
| `App:Destination` | `"Local"` | `Local` writes files to disk. `Brain` opens a pull request (needs `GITHUB_TOKEN`) |
| `App:GitHubRepo` | `"vivekanand-ust/confluence-automation"` | Repo for pull requests. Change this if your fork or team repo differs |
| `App:GitHubBranch` | `"main"` | Base branch for pull requests. The app never commits to it directly |
| `App:LlmBaseUrl` | `"https://api.groq.com/openai/v1"` | Must be `https`. The API refuses to start with a non-https URL |
| `App:LlmModel` | `"openai/gpt-oss-120b"` | Groq model name |
| `App:ClaudeCodePath` | `"claude"` | Command used for "Generate from all three". Set a full path if `claude` is not on PATH |
| `App:SchedulesEnabled` | `false` | Keep `false` unless you are testing scheduled runs |

**Do not edit `appsettings.json` for your own machine settings** (for example, a Confluence host). Those edits would be
committed by accident. Instead, override a value with an environment variable. ASP.NET reads `App__Key` names, using
double underscores for nesting and for list items:

```powershell
# Example: set a value for this user only
[Environment]::SetEnvironmentVariable('App__ClaudeCodePath', 'C:\Users\<you>\.local\bin\claude.exe', 'User')
```

Environment variables override `appsettings.json`. Restart your terminal after setting them.

Settings changed through the API (`PUT /api/v1/settings`) last only until the API process stops. They are not saved to disk.

---

## 7. Run the API

From the repository root:

```powershell
dotnet run --project src/RequirementStories.Api
```

Leave this terminal open. The first start:

- creates `requirement-stories.db` in the repo root (SQLite, git-ignored)
- marks any job left unfinished by an earlier run as `Failed` with "interrupted by restart"

Check it in a second terminal:

```powershell
curl.exe http://localhost:5077/health
# Expect: {"status":"Healthy"}
```

Also open http://localhost:5077/api/v1/sources in a browser. You should see JSON that lists the `brain/requirements` source.

If port 5077 is already in use, stop the other process. The port is set in `src/RequirementStories.Api/Properties/launchSettings.json`.

---

## 8. Run the web UI

Open a **second** terminal:

```powershell
cd web
npm install
npm start
```

`npm install` takes a few minutes on first run. `npm start` serves the app on http://localhost:4200. It forwards `/api` and
`/health` to the API on port 5077 (`web/proxy.conf.json`), so **the API must already be running**.

Check: open http://localhost:4200. The sources screen should load without errors.

Note: CORS on the API allows only `http://localhost:4200`. If you open the UI on another port, requests will fail.

---

## 9. First end-to-end run (local files)

1. Put one test requirement file in `brain/requirements/`. Supported types: `.docx`, `.pdf`, `.md`, `.txt`, `.html`.
   Use a small, non-sensitive test document.
2. Open http://localhost:4200, go to **Sources**, and check that the folder appears with your file.
3. Start a job from the source. Use destination **Local**.
4. Open **Jobs** and wait for the job status to reach `Published`. Each item has a result: `Generated`, `Cached`,
   `Blocked` or `Failed`.
5. Find the output under `brain/userstories/general/`.

A single item can be `Failed` or `Blocked` without failing the whole job. `Blocked` means the sensitive-data scanner matched
something. The matched text is not shown to you, by design. A job that produces zero stories ends as `Failed`.

---

## 10. Optional: Confluence (mcp-atlassian)

Skip this section unless you need to read Confluence pages.

1. Install the server. The version used by the team is **0.24.6**, which matches the protocol version the client is pinned to:

   ```powershell
   pip install mcp-atlassian==0.24.6
   ```

   Find the installed executable with `where.exe mcp-atlassian`. If pip installed it into a virtual environment, note the full path.

2. Create a Confluence API token at https://id.atlassian.com/manage-profile/security/api-tokens.

3. Set these user environment variables (same method as section 5):

   - `CONFLUENCE_URL`, for example `https://<your-site>.atlassian.net`
   - `CONFLUENCE_USERNAME`, your Atlassian email
   - `CONFLUENCE_API_TOKEN`, the token from step 2

4. Point the API at the server, without editing `appsettings.json`. Use the environment-variable override form from section 6:

   ```powershell
   [Environment]::SetEnvironmentVariable('App__ConfluenceCommand', 'C:\path\to\mcp-atlassian.exe', 'User')
   [Environment]::SetEnvironmentVariable('App__ConfluenceHost', '<your-site>.atlassian.net', 'User')
   [Environment]::SetEnvironmentVariable('App__ConfluenceSpaces__0', '<SPACE-KEY>', 'User')
   ```

   `ConfluenceArgs` defaults to `--read-only`. Keep it. The app must only read from Confluence.

5. Restart the API. Check with `GET /api/v1/confluence/spaces`. It should list the space keys you configured.

The MCP server starts only on first use. It is a child process of the API. Stopping the API should also stop it. Check Task
Manager for `mcp-atlassian` after you stop the API. None should remain.

Do not put Confluence page text into a committed file. Page text is sent to Groq for summaries (see section 13).

---

## 11. Optional: "Generate from all three" (Claude Code CLI)

This feature runs your local Claude Code install in print mode, using your own login. It is not needed for normal jobs.

1. Install Claude Code by following the current instructions at https://docs.claude.com/en/docs/claude-code.
2. Run `claude` once in a terminal and log in.
3. Check `claude -p "say ok"` returns text.
4. If `claude` is not on PATH, set `App__ClaudeCodePath` to the full path (section 6).

The headless agent runs with `Bash`, `Edit`, `Write` and `NotebookEdit` disabled. The application writes the files, not the model.

---

## 12. Running the tests

```powershell
# Everything (backend)
dotnet test RequirementStories.sln

# One project
dotnet test tests/RequirementStories.UnitTests

# One class
dotnet test tests/RequirementStories.UnitTests --filter "FullyQualifiedName~ProjectReferenceRulesTests"

# Frontend unit tests (Karma; needs a Chrome browser available to Karma)
cd web
npm test
```

The integration tests use fake Confluence and LLM clients, so the default test run needs no API keys and no network.

---

## 13. Security and data rules for everyone on the team

- **Never commit secrets.** Keys and tokens belong in environment variables only. `.gitignore` does not protect you from
  pasting a key into `appsettings.json`.
- **Do not commit requirement documents** to `brain/requirements/`. That folder is for local input. Generated stories under
  `brain/userstories/` are committed through pull requests, not directly.
- **Groq receives the text of every item you generate from.** Confirm with your compliance owner that this is allowed for
  your documents before you run real customer material (open item A20 in the project plan).
- The app never publishes to `main`. The `Brain` destination opens one pull request per source document.
- Sensitive-data blocks are intentional. Do not disable the scanner to get a job through.
- Patient records, government ID numbers (SSN, Aadhaar, PAN, passport, driver's licence) and card numbers must not be
  put into input files or prompts.

---

## 14. Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| `dotnet` says "No .NET SDKs were detected" or a 10.x SDK is missing | Wrong or missing SDK | Install .NET SDK 10.0.x (section 2). Open a new terminal |
| Build error about a target framework | SDK is 9.x or 11+ | `dotnet --list-sdks` and install 10.x |
| API fails with `App:LlmBaseUrl must be an absolute https URL` | `LlmBaseUrl` changed to `http://` | Use an `https://` URL |
| Items fail with `GROQ_API_KEY is not set` | Variable not visible to the API | Set it (section 5), then **restart the terminal** that runs `dotnet run` |
| Job marked `Failed` with zero stories | No item produced a valid story set | Open the job's item list for the reason on each item. Check the Groq key and the model name |
| Job stays in `Queued` or `Generating` | Long document or slow LLM response | Wait. Cancel is only honoured while `Queued` or `Generating` |
| `Address already in use` on 5077 or 4200 | Another process holds the port | Find it with `netstat -ano \| findstr :5077` and stop it, or change the port |
| Web UI shows errors and the network tab shows `ECONNREFUSED` on `/api` | API is not running | Start the API first (section 7) |
| Browser CORS error on `localhost:4200` | UI opened on a different origin | Use `http://localhost:4200` exactly |
| `npm install` fails with `EBADENGINE` | Node too old for Angular 20 | Install Node 22 LTS |
| `requirement-stories.db is locked` | Two API processes running from the same folder | Stop the extra one |
| Schema or test data looks wrong after a code change | Old local database | Stop the API, delete `requirement-stories.db` (and `-shm` / `-wal` files) in the repo root, start again. This deletes your job history |
| Pull request not created (`Brain` destination) | `GITHUB_TOKEN` missing, or no permission on the repo | Set the token with contents and pull-request write access to `App:GitHubRepo` |
| Confluence calls fail with "not configured" | `App__ConfluenceCommand` not set | Complete section 10 |
| Changed environment variables seem ignored | Terminal or IDE started before the change | Close all terminals and editors, reopen, run again |

Where to look when something fails:

- API log: the terminal running `dotnet run`. The code is written to keep document content out of logs, so expect
  exception types and messages, not document text.
- Browser: the Jobs screen shows the status and reason for each item.

---

## 15. Quick checklist for a new machine

- [ ] Git, .NET SDK 10.x, Node 22 LTS installed and checked
- [ ] Repository cloned and `main` checked out
- [ ] `dotnet build` and `dotnet test` run from the repo root
- [ ] `GROQ_API_KEY` set as a user variable, and a new terminal sees it
- [ ] `dotnet run --project src/RequirementStories.Api` running; `/health` returns Healthy
- [ ] `cd web; npm install; npm start` running; http://localhost:4200 loads
- [ ] A test file in `brain/requirements/` produced output under `brain/userstories/general/`
- [ ] (Optional) Confluence, Claude Code, and `GITHUB_TOKEN` configured only if you need them
