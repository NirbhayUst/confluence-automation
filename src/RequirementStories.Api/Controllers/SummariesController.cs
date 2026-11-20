using Microsoft.AspNetCore.Mvc;
using RequirementStories.Api.Jobs;
using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.Api.Controllers;

public sealed record SummaryRequest(string? PageUrl);

// FR-SRC-10: summarise one Confluence page given by its full URL. Every check runs before any MCP call (FR-SRC-07).
// Ruling (Task 8b): the run is awaited, so the summary file exists when the response arrives; 202 carries the job id.
[Route("api/v1/summaries")]
public sealed class SummariesController(
    RuntimeSettings runtime,
    JobRunnerFactory runners,
    IMcpClient mcp,
    IDocumentReader reader) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SummaryRequest request, CancellationToken ct)
    {
        var settings = runtime.Current;
        if (string.IsNullOrWhiteSpace(request.PageUrl))
            return Problem("a Confluence page URL is required", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrWhiteSpace(settings.ConfluenceHost))
            return Problem("the Confluence host is not configured", statusCode: StatusCodes.Status400BadRequest);
        if (!ConfluencePageReference.TryParse(request.PageUrl, settings.ConfluenceHost, out var reference) || reference is null)
            return Problem("a full Confluence page URL on the configured host is required (FR-SRC-10)", statusCode: StatusCodes.Status400BadRequest);

        var allowed = new HashSet<string>(settings.ConfluenceSpaces, StringComparer.Ordinal);
        if (!allowed.Contains(reference.SpaceKey))
            return Problem("space is not on the allow-list (FR-SRC-07)", statusCode: StatusCodes.Status400BadRequest);

        var source = new ConfluenceMcpSource(mcp, reader, allowed);
        var options = new GenerationOptions("1.0", Granularity.PerRequirementHeading, settings.OllamaModel, ForceRegenerate: false);
        var jobId = Guid.NewGuid().ToString("N");
        var job = await runners.Create(source).RunAsync(
            new JobRequest(jobId, [reference.PageId], options, Destination.Local, settings.Area, settings.GitHubRepo, settings.GitHubBranch, "manual"),
            ct);

        return Accepted(new { id = job.Id, status = job.Status.ToString() });
    }
}
