using Microsoft.AspNetCore.Mvc;
using RequirementStories.Api.Jobs;
using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.Api.Summaries;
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
    // FR-SRC-10: the summary written for one page, shown after Summarise. 404 until one has been written.
    [HttpGet]
    public IActionResult Get([FromQuery] string? pageId)
    {
        if (string.IsNullOrWhiteSpace(pageId) || !pageId.All(char.IsAsciiDigit))
            return Problem("a numeric page id is required", statusCode: StatusCodes.Status400BadRequest);

        var settings = runtime.Current;
        var summary = SummaryFileFinder.Find(Path.Combine(settings.OutputRoot, "userstories", settings.Area), pageId);
        if (summary is null)
            return Problem("no summary has been written for this page", statusCode: StatusCodes.Status404NotFound);

        return Ok(new { summary.Title, summary.SourceLocation, summary.GeneratedBy, summary.UpdatedAt, summary.Markdown });
    }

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

        // Reviewer finding 7: the URL names the space, but the page may live elsewhere. Check the page's real space
        // with a search that returns no body, before any content is read.
        if (!await mcp.PageIsInSpaceAsync(reference.PageId, reference.SpaceKey, ct))
            return Problem("the page is not in the space named in its URL (FR-SRC-07)", statusCode: StatusCodes.Status400BadRequest);

        var source = new ConfluenceMcpSource(mcp, reader, allowed);
        var options = new GenerationOptions("1.0", Granularity.PerRequirementHeading, settings.LlmModel, ForceRegenerate: false);
        var jobId = Guid.NewGuid().ToString("N");

        // Reviewer finding 3: the run does not follow the HTTP request. A client that disconnects does not leave the job
        // half-finished, and a slow model fails the item with a reason instead of hanging the job.
        var job = await runners.Create(source).RunAsync(
            new JobRequest(jobId, [reference.PageId], options, Destination.Local, settings.Area, settings.GitHubRepo, settings.GitHubBranch, "manual"),
            CancellationToken.None);

        // Reviewer finding 9: answer with the outcome. 422 when the summary was not written.
        return job.Status == JobStatus.Published
            ? Ok(new { id = job.Id, status = job.Status.ToString() })
            : StatusCode(StatusCodes.Status422UnprocessableEntity, new { id = job.Id, status = job.Status.ToString(), reason = job.FailureReason });
    }
}
