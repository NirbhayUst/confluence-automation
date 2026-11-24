using Microsoft.AspNetCore.Mvc;
using RequirementStories.Api.Settings;
using RequirementStories.Infrastructure;

namespace RequirementStories.Api.Controllers;

public sealed record ConfluencePageDto(string PageId, string Title, DateTimeOffset LastModified, string SummaryUrl);

// FR-SRC-07, FR-SRC-10: browse the pages of the allowed Confluence spaces, so one can be summarised from the Documents screen.
// Only allow-listed spaces are listed. Each row carries the full page URL that POST /api/v1/summaries expects, built here
// because the search result's own URL omits "/wiki".
[ApiController]
[Route("api/v1/confluence")]
public sealed class ConfluencePagesController(RuntimeSettings runtime, IMcpClient mcp) : ControllerBase
{
    [HttpGet("spaces")]
    public IActionResult Spaces()
    {
        var settings = runtime.Current;
        return Ok(new { host = settings.ConfluenceHost, spaces = settings.ConfluenceSpaces });
    }

    [HttpGet("pages")]
    public async Task<IActionResult> Pages([FromQuery] string? space, CancellationToken ct)
    {
        var settings = runtime.Current;
        if (string.IsNullOrWhiteSpace(space) || !settings.ConfluenceSpaces.Contains(space, StringComparer.Ordinal))
            return Problem("space is not on the allow-list (FR-SRC-07)", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrWhiteSpace(settings.ConfluenceHost))
            return Problem("the Confluence host is not configured", statusCode: StatusCodes.Status400BadRequest);

        try
        {
            var pages = await mcp.ListPagesAsync(space, ct);
            return Ok(pages.Select(p => new ConfluencePageDto(
                p.PageId,
                p.Title,
                p.LastModified,
                $"https://{settings.ConfluenceHost}/wiki/spaces/{space}/pages/{p.PageId}")));
        }
        catch (NotConfiguredException e)
        {
            return Problem(e.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (McpToolException e)
        {
            return Problem(e.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
