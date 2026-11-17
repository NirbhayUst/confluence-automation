using Microsoft.AspNetCore.Mvc;
using RequirementStories.Api.Jobs;
using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.Api.Controllers;

public sealed record CreateJobRequest(
    string[]? ItemIds,
    bool ForceRegenerate,
    string? Granularity,
    string? TemplateVersion,
    string? Destination);

public sealed record AddSourceRequest(string? Path);

public sealed record SettingsRequest(
    string? OutputRoot,
    string? Area,
    string? Model,
    int TokenBudgetChars,
    string? Destination,
    string? GitHubBranch);

public sealed record SettingsResponse(
    string OutputRoot,
    string Area,
    string Model,
    int TokenBudgetChars,
    string Destination,
    string GitHubBranch,
    bool AnthropicApiKeyConfigured,
    bool GitHubTokenConfigured);

public sealed record JobItemDto(string SourceId, string Result, string? ErrorMessage);

public sealed record JobDto(
    string Id,
    string Status,
    string Destination,
    string Area,
    string Model,
    string TemplateVersion,
    string Granularity,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    string? FailureReason,
    IReadOnlyList<JobItemDto> Items,
    IReadOnlyList<string> PullRequestUrls,
    int TokensIn,
    int TokensOut);

internal static class Mapping
{
    public static JobDto ToDto(Job job) => new(
        job.Id, job.Status.ToString(), job.Destination.ToString(), job.Area, job.Model, job.TemplateVersion,
        job.Granularity.ToString(), job.CreatedAt, job.FinishedAt, job.FailureReason,
        job.Items.Select(i => new JobItemDto(i.SourceId, i.Result.ToString(), i.ErrorMessage)).ToList(),
        job.PullRequestUrls, job.TokensIn, job.TokensOut);
}

// FR-SRC-01, FR-SRC-02: register and list local folders inside the allowed roots (A16).
[ApiController]
[Route("api/v1/sources")]
public sealed class SourcesController(AllowedRootPolicy policy, IRequirementSource source, RuntimeSettings runtime) : ControllerBase
{
    [HttpGet]
    public IActionResult List() => Ok(runtime.Current.AllowedRoots.Select((root, i) => new
    {
        id = "root-" + i,
        kind = "local",
        name = Path.GetFileName(Path.TrimEndingDirectorySeparator(root)),
        enabled = true,
    }));

    // FR-SRC-01: a path outside the allowed roots is refused. The response never echoes the path.
    [HttpPost]
    public IActionResult Add([FromBody] AddSourceRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Path))
            return Problem("a folder path is required", statusCode: StatusCodes.Status400BadRequest);

        var check = policy.Validate(request.Path);
        if (!check.IsValid)
            return Problem(check.Reason, statusCode: StatusCodes.Status400BadRequest);
        if (!Directory.Exists(request.Path))
            return Problem("folder does not exist", statusCode: StatusCodes.Status400BadRequest);

        var id = SourceIds.ShortHash(Path.GetFullPath(request.Path));
        return Created("/api/v1/sources/" + id, new { id, kind = "local", enabled = true });
    }

    [HttpGet("{id}/items")]
    public async Task<IActionResult> Items(string id, CancellationToken ct)
    {
        if (!runtime.Current.AllowedRoots.Select((_, i) => "root-" + i).Contains(id))
            return Problem("source not found", statusCode: StatusCodes.Status404NotFound);

        var rows = await source.ListItemsAsync(new SourceQuery(runtime.Current.AllowedRoots.Select(Path.GetFullPath).First()), ct);
        return Ok(rows.Select(r => new
        {
            r.SourceId,
            r.RelativePath,
            r.SizeBytes,
            r.LastModified,
            r.Type,
            r.SkipReason,
        }));
    }
}

// FR-JOB-01..03: create, read, and cancel jobs.
[ApiController]
[Route("api/v1/jobs")]
public sealed class JobsController(JobService jobs, IJobStore store, RuntimeSettings runtime) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateJobRequest request, CancellationToken ct)
    {
        if (request.ItemIds is null || request.ItemIds.Length == 0)
            return Problem("select at least one document", statusCode: StatusCodes.Status400BadRequest);
        if (!Enum.TryParse<Granularity>(request.Granularity ?? "PerRequirementHeading", ignoreCase: true, out var granularity))
            return Problem("unknown granularity", statusCode: StatusCodes.Status400BadRequest);
        if (!Enum.TryParse<Destination>(request.Destination ?? "Local", ignoreCase: true, out var destination))
            return Problem("unknown destination", statusCode: StatusCodes.Status400BadRequest);

        var settings = runtime.Current;
        // FR-OUT-02: the brain destination is offered only when GitHub is configured.
        if (destination == Destination.Brain && (string.IsNullOrWhiteSpace(settings.GitHubRepo) || EnvironmentSecrets.GitHubToken is null))
            return Problem("GitHub is not configured for publication", statusCode: StatusCodes.Status400BadRequest);

        var jobId = Guid.NewGuid().ToString("N");
        var options = new GenerationOptions(
            request.TemplateVersion ?? "1.0", granularity, settings.Model, request.ForceRegenerate);
        var jobRequest = new JobRequest(
            jobId, request.ItemIds, options, destination, settings.Area, settings.GitHubRepo, settings.GitHubBranch);

        jobs.Start(jobRequest);
        await Task.CompletedTask;
        return Accepted("/api/v1/jobs/" + jobId, new { id = jobId, status = "Queued" });
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok((await store.ListAsync(ct)).Select(Mapping.ToDto));

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var job = await store.GetAsync(id, ct);
        return job is null
            ? Problem("job not found", statusCode: StatusCodes.Status404NotFound)
            : Ok(Mapping.ToDto(job));
    }

    [HttpPost("{id}/cancel")]
    public async Task<IActionResult> Cancel(string id)
    {
        var job = await jobs.CancelAsync(id);
        if (job is null)
            return Problem("job not found", statusCode: StatusCodes.Status404NotFound);
        return job.Status == JobStatus.Cancelled
            ? Ok(Mapping.ToDto(job))
            : Problem("job can only be cancelled while queued or generating", statusCode: StatusCodes.Status409Conflict);
    }
}

// FR-CFG-01, FR-CFG-02: read and update settings. Responses say whether a secret is set, never its value.
[ApiController]
[Route("api/v1/settings")]
public sealed class SettingsController(RuntimeSettings runtime) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(ToResponse(runtime.Current));

    [HttpPut]
    public IActionResult Put([FromBody] SettingsRequest request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.OutputRoot))
            errors.Add("output folder is required");
        if (string.IsNullOrWhiteSpace(request.Area) || !System.Text.RegularExpressions.Regex.IsMatch(request.Area, "^[a-z0-9]+(-[a-z0-9]+)*$"))
            errors.Add("area must be lowercase words separated by hyphens");
        if (string.IsNullOrWhiteSpace(request.Model))
            errors.Add("model is required");
        if (request.TokenBudgetChars is < 1000 or > 200000)
            errors.Add("token budget must be between 1000 and 200000 characters");
        if (!Enum.TryParse<Destination>(request.Destination ?? "Local", ignoreCase: true, out var destination))
            errors.Add("unknown destination");
        if (string.IsNullOrWhiteSpace(request.GitHubBranch))
            errors.Add("branch is required");
        if (errors.Count > 0)
            return Problem(string.Join("; ", errors), statusCode: StatusCodes.Status400BadRequest);

        var current = runtime.Current;
        runtime.Replace(current with
        {
            OutputRoot = request.OutputRoot!,
            Area = request.Area!,
            Model = request.Model!,
            TokenBudgetChars = request.TokenBudgetChars,
            Destination = destination,
            GitHubBranch = request.GitHubBranch!,
        });
        return Ok(ToResponse(runtime.Current));
    }

    private static SettingsResponse ToResponse(AppSettings s) => new(
        s.OutputRoot, s.Area, s.Model, s.TokenBudgetChars, s.Destination.ToString(), s.GitHubBranch,
        !string.IsNullOrEmpty(EnvironmentSecrets.AnthropicApiKey),
        !string.IsNullOrEmpty(EnvironmentSecrets.GitHubToken));
}
