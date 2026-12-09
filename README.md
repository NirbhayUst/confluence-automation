# confluence-automation

An ASP.NET Core API that reads a Confluence folder, consolidates it with Groq into `functional.md` and `design.md`,
then writes two spec files with the Superpower and SpecKit tools.

Full setup, configuration and troubleshooting are in [docs/SETUP.md](docs/SETUP.md).

## Clone and run the API

### 1. Install the prerequisites

- **.NET SDK 10.0** (`dotnet --list-sdks` should show a `10.0.` line)
- **Python 3.10+** and `pip install mcp-atlassian==0.24.6`
- **Claude Code CLI**, logged in once with `claude`
- A **Groq API key** and a **Confluence API token**

### 2. Clone the repository

```powershell
git clone https://github.com/NirbhayUst/confluence-automation.git
cd confluence-automation
git checkout Develop_feature_Conf_automation
```

### 3. Build and test

Run these from the repository root (the folder with `RequirementStories.sln`):

```powershell
dotnet build RequirementStories.sln
dotnet test --solution RequirementStories.sln
```

Use `--solution` with `dotnet test`. The build should show 0 errors, and the tests should pass.

### 4. Set secrets

Secrets come only from environment variables. Set them for your user account, then open a new terminal:

```powershell
[Environment]::SetEnvironmentVariable('GROQ_API_KEY', '<your-groq-key>', 'User')
[Environment]::SetEnvironmentVariable('CONFLUENCE_URL', 'https://your-site.atlassian.net', 'User')
[Environment]::SetEnvironmentVariable('CONFLUENCE_USERNAME', '<your-email>', 'User')
[Environment]::SetEnvironmentVariable('CONFLUENCE_API_TOKEN', '<your-confluence-token>', 'User')
```

### 5. Set your settings

Edit `src/RequirementStories.Api/appsettings.json`, under `App`:

- `ClaudeCodePath`: the full path to `claude.exe` (find it with `(Get-Command claude).Source`)
- `ConfluenceCommand`: the full path to `mcp-atlassian.exe` (find it with `(Get-Command mcp-atlassian).Source`)
- `ConfluenceHost`: your site host, for example `your-site.atlassian.net`

Set your Confluence space key through an environment variable, so it stays out of git:

```powershell
[Environment]::SetEnvironmentVariable('App__ConfluenceSpaces__0', '<space-key>', 'User')
```

The space key is the part of the Confluence URL after `/wiki/spaces/`. Open a new terminal after setting variables.

### 6. Start the API

From the repository root:

```powershell
dotnet run --project src/RequirementStories.Api --launch-profile http
```

Leave this terminal open. In a second terminal, check that it is up:

```powershell
curl.exe http://localhost:5077/health
```

Expected output: `{"status":"Healthy"}`

### 7. Run a job

Copy the URL of your Confluence root folder from the browser, then start a job:

```powershell
$body = '{"folderUrl":"https://your-site.atlassian.net/wiki/spaces/<space-key>/folder/<folder-id>/<Name>"}'
Invoke-RestMethod -Method Post -Uri http://localhost:5077/api/v1/pipeline -ContentType 'application/json' -Body $body
```

The response contains an `id`. Check progress with it:

```powershell
Invoke-RestMethod http://localhost:5077/api/v1/pipeline/<id>
```

When the status is `Published`, the output is in `brain/userstories/general/<project>/`:

```
functional.md
design.md
Superpower/specs/spec.md
SpecKit/spec.md
```

A full run takes several minutes. If the status is `Failed`, the `failureReason` field says why. See
[docs/SETUP.md](docs/SETUP.md#8-troubleshooting) for the common causes.

## API endpoints

Base URL: `http://localhost:5077`. Responses are JSON. Errors use the problem-details format, with a `detail` field that
says what to fix.

| Method | Path | Purpose |
|---|---|---|
| `GET` | `/health` | Liveness check. Returns `{"status":"Healthy"}` |
| `POST` | `/api/v1/pipeline` | Start a job for a Confluence root folder. Returns `202` |
| `GET` | `/api/v1/pipeline/{id}` | Read a job's status, items and outputs. Returns `200`, or `404` if the id is unknown |

### Start a job: `POST /api/v1/pipeline`

Request body:

```json
{ "folderUrl": "https://your-site.atlassian.net/wiki/spaces/<space-key>/folder/<folder-id>/<Name>" }
```

- `folderUrl` must be a full folder or page URL on `App:ConfluenceHost`, in a space listed in `App:ConfluenceSpaces`.
- A page URL (`/pages/<id>`) also works as the root.

Response: `202 Accepted`, with a `Location` header pointing at the job:

```json
{ "id": "b6362d5f22ce443db81612599eebb09d", "status": "Queued" }
```

Example (PowerShell):

```powershell
$body = '{"folderUrl":"https://your-site.atlassian.net/wiki/spaces/<space-key>/folder/<folder-id>/<Name>"}'
Invoke-RestMethod -Method Post -Uri http://localhost:5077/api/v1/pipeline -ContentType 'application/json' -Body $body
```

Example (curl, Windows):

```powershell
curl.exe -X POST -H "Content-Type: application/json" -d "{\"folderUrl\":\"https://your-site.atlassian.net/wiki/spaces/<space-key>/folder/<folder-id>/<Name>\"}" http://localhost:5077/api/v1/pipeline
```

Errors (all `400`, with a `detail` message):

| `detail` | Cause |
|---|---|
| `a Confluence root folder URL is required` | `folderUrl` is missing or empty |
| `the Confluence host is not configured` | `App:ConfluenceHost` is empty |
| `a full Confluence folder or page URL on the configured host is required` | The URL is malformed or on another host |
| `space is not on the allow-list` | The space is not in `App:ConfluenceSpaces` |

### Read a job: `GET /api/v1/pipeline/{id}`

```powershell
Invoke-RestMethod http://localhost:5077/api/v1/pipeline/<id>
```

```json
{
  "id": "b6362d5f22ce443db81612599eebb09d",
  "status": "Published",
  "project": "CashPayment",
  "rootFolderId": "2064385",
  "createdAt": "2026-12-08T09:06:27.1386682+00:00",
  "finishedAt": "2026-12-08T09:09:41.8489962+00:00",
  "failureReason": null,
  "items": [
    { "sourceId": "superpower", "path": "brain\\userstories\\general\\cashpayment\\Superpower\\specs\\spec.md", "result": "Generated", "errorMessage": null }
  ],
  "outputs": [
    "brain\\userstories\\general\\cashpayment\\functional.md",
    "brain\\userstories\\general\\cashpayment\\design.md"
  ]
}
```

- `status` is one of `Queued`, `Parsing`, `Generating`, `Publishing`, `Published`, `Failed`. Poll until it is `Published`
  or `Failed`.
- `items[].result` is `Generated`, `Blocked` (sensitive data found, the item was not sent) or `Failed`.
- `outputs` lists the paths written, relative to the repository root.
- The response above is shortened: `items` and `outputs` contain more entries in a real run.

### Health check: `GET /health`

```powershell
curl.exe http://localhost:5077/health
```

Returns `{"status":"Healthy"}` when the API is running.
