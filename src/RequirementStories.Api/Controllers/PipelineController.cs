using Microsoft.AspNetCore.Mvc;
using RequirementStories.Api.Pipeline;
using RequirementStories.Api.Settings;
using RequirementStories.Application.Pipeline;
using RequirementStories.Application.Sources;

namespace RequirementStories.Api.Controllers;

public sealed record PipelineRequest(string? FolderUrl);

// The one endpoint: give a Confluence root folder URL, get a job id, then poll the job until it is Published or Failed.
[ApiController]
[Route("api/v1/pipeline")]
public sealed class PipelineController(AppSettings settings, PipelineJobs jobs, IJobStore store) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start([FromBody] PipelineRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.FolderUrl))
            return Problem("a Confluence root folder URL is required", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrWhiteSpace(settings.ConfluenceHost))
            return Problem("the Confluence host is not configured", statusCode: StatusCodes.Status400BadRequest);
        if (!ConfluenceRootReference.TryParse(request.FolderUrl, settings.ConfluenceHost, out var root) || root is null)
            return Problem("a full Confluence folder or page URL on the configured host is required", statusCode: StatusCodes.Status400BadRequest);
        if (!settings.ConfluenceSpaces.Contains(root.SpaceKey, StringComparer.Ordinal))
            return Problem("space is not on the allow-list", statusCode: StatusCodes.Status400BadRequest);

        var jobId = await jobs.StartAsync(root.SpaceKey, root.RootId, ct);
        return Accepted($"/api/v1/pipeline/{jobId}", new { id = jobId, status = "Queued" });
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var job = await store.GetAsync(id, ct);
        if (job is null)
            return Problem("no job with this id", statusCode: StatusCodes.Status404NotFound);
        return Ok(job);
    }
}
