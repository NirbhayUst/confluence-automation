using Microsoft.AspNetCore.Mvc;
using RequirementStories.Api.RequirementDocs;
using RequirementStories.Api.Settings;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Sources;
using RequirementStories.Infrastructure;
using RequirementStories.Infrastructure.Headless;

namespace RequirementStories.Api.Controllers;

public sealed record RequirementDocRequest(string? PageUrl);

// "Generate from all three": one Confluence page, three headless Claude Code runs (Superpowers, SpecKit, Claude).
// The request returns at once with a run id; the runs continue in the background and the client polls the run.
[Route("api/v1/requirement-docs")]
public sealed class RequirementDocsController(
    RuntimeSettings runtime,
    IMcpClient mcp,
    IDocumentReader reader,
    RequirementDocRunStore runs,
    ILogger<RequirementDocsController> logger) : ControllerBase
{
    private const int TimeoutMinutes = 15;

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] RequirementDocRequest request, CancellationToken ct)
    {
        var settings = runtime.Current;
        if (string.IsNullOrWhiteSpace(request.PageUrl))
            return Problem("a Confluence page URL is required", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrWhiteSpace(settings.ConfluenceHost))
            return Problem("the Confluence host is not configured", statusCode: StatusCodes.Status400BadRequest);
        if (!ConfluencePageReference.TryParse(request.PageUrl, settings.ConfluenceHost, out var reference) || reference is null)
            return Problem("a full Confluence page URL on the configured host is required", statusCode: StatusCodes.Status400BadRequest);

        var allowed = new HashSet<string>(settings.ConfluenceSpaces, StringComparer.Ordinal);
        if (!allowed.Contains(reference.SpaceKey))
            return Problem("space is not on the allow-list (FR-SRC-07)", statusCode: StatusCodes.Status400BadRequest);
        if (!await mcp.PageIsInSpaceAsync(reference.PageId, reference.SpaceKey, ct))
            return Problem("the page is not in the space named in its URL (FR-SRC-07)", statusCode: StatusCodes.Status400BadRequest);

        var runId = runs.Create(RequirementDocPrompts.Generators);
        _ = Task.Run(() => RunAsync(runId, reference.PageId, request.PageUrl!, allowed, settings));
        return Accepted(new { runId });
    }

    [HttpGet("{runId}")]
    public IActionResult Get(string runId)
    {
        var run = runs.Get(runId);
        if (run is null)
            return Problem("no run with this id", statusCode: StatusCodes.Status404NotFound);

        // generators: one entry per generator, in order. state is Waiting, Running, Saved or Failed.
        return Ok(new
        {
            status = run.Status,
            reason = run.FailureReason,
            generators = run.Generators.Select(g => new { g.Generator, g.State, g.Path, g.Reason }),
        });
    }

    private async Task RunAsync(string runId, string pageId, string pageUrl, IReadOnlySet<string> allowed, AppSettings settings)
    {
        var run = runs.Get(runId)!;
        try
        {
            var source = new ConfluenceMcpSource(mcp, reader, allowed);
            var item = await source.GetItemAsync(pageId, CancellationToken.None);
            var text = item.RawContent ?? item.PlainText;

            var agent = new ClaudeCodeAgent(
                settings.ClaudeCodePath,
                RepoRoot.Resolve("."),
                TimeSpan.FromMinutes(TimeoutMinutes));

            var output = Path.Combine(settings.OutputRoot, "userstories", settings.Area);
            var results = await RequirementDocRun.ExecuteAsync(
                item.Title, pageUrl, text, output, agent, CancellationToken.None,
                onStarted: generator => run.Update(new GeneratorProgress(generator, "Running", null, null)),
                onFinished: r => run.Update(r.Saved
                    ? new GeneratorProgress(r.Generator, "Saved", r.Path, null)
                    : new GeneratorProgress(r.Generator, "Failed", null, r.Reason)));
            run.Status = results.Any(r => r.Saved) ? "Finished" : "Failed";
            if (run.Status == "Failed")
                run.FailureReason = "no document passed the template check";
        }
        catch (Exception e)
        {
            // The reason never includes page text: only the exception type is kept.
            logger.LogWarning("requirement-doc run {RunId} failed with {Type}", runId, e.GetType().Name);
            run.FailureReason = "the run could not start or read the page";
            run.Status = "Failed";
        }
    }
}
