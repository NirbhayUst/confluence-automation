using System.Globalization;
using System.Text.Json.Nodes;

namespace RequirementStories.Infrastructure;

// FR-SRC-05, FR-SRC-09: maps the two Confluence tools of mcp-atlassian onto IMcpClient. The tool names and their
// arguments are the server's own; they are fixed here and confirmed by the Task 5 capture.
public sealed class ConfluenceMcpClient(StdioMcpClient mcp) : IMcpClient, IAsyncDisposable
{
    private const int SearchLimit = 50;

    // Review focus 4: disposing the client stops the server process.
    public async ValueTask DisposeAsync() => await mcp.DisposeAsync();

    public async Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct)
    {
        // Every space key is quoted: personal space keys start with "~" and must be quoted in CQL.
        var args = new JsonObject
        {
            ["query"] = $"space = \"{space}\" AND type = page",
            ["limit"] = SearchLimit,
            ["spaces_filter"] = space,
        };
        var text = await mcp.CallToolAsync("confluence_search", args, ct);
        var items = JsonNode.Parse(text)?.AsArray() ?? [];

        // Reviewer finding 8: a search that fills its limit may have more pages. Listing is not paginated in v0.9, so a
        // full result is an error, not a silent cut.
        if (items.Count >= SearchLimit)
            throw new McpToolException($"the space has {SearchLimit} or more pages; listing is capped at {SearchLimit} in v0.9 and would be truncated");

        return items
            .OfType<JsonObject>()
            .Select(item => new McpPageSummary(
                PageId: item["id"]!.GetValue<string>(),
                Title: item["title"]!.GetValue<string>(),
                Url: item["url"]!.GetValue<string>(),
                LastModified: ParseUpdated(item["updated"]!.GetValue<string>())))
            .ToList();
    }

    // FR-SRC-10: a search by id and space. Its result carries no body, so the page's content is not read here.
    public async Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct)
    {
        var args = new JsonObject
        {
            ["query"] = $"id = {pageId} AND space = \"{space}\"",
            ["limit"] = 1,
            ["spaces_filter"] = space,
        };
        var text = await mcp.CallToolAsync("confluence_search", args, ct);
        return (JsonNode.Parse(text)?.AsArray().Count ?? 0) > 0;
    }

    public async Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct)
    {
        var args = new JsonObject
        {
            ["page_id"] = pageId,
            ["convert_to_markdown"] = asMarkdown,
            ["include_metadata"] = true,
        };
        var text = await mcp.CallToolAsync("confluence_get_page", args, ct);
        var metadata = JsonNode.Parse(text)!["metadata"]!.AsObject();

        return new McpPage(
            PageId: metadata["id"]!.GetValue<string>(),
            SpaceKey: metadata["space"]!["key"]!.GetValue<string>(),
            Title: metadata["title"]!.GetValue<string>(),
            Url: metadata["url"]!.GetValue<string>(),
            Body: metadata["content"]!["value"]!.GetValue<string>(),
            LastModified: ParseUpdated(metadata["updated"]!.GetValue<string>()));
    }

    // The server writes "2026-11-19 13:10:29 India Standard Time". The first 19 characters are local time; the
    // trailing zone name gives the offset. An unknown zone name falls back to UTC (Task 5 ruling).
    public static DateTimeOffset ParseUpdated(string updated)
    {
        var local = DateTime.ParseExact(updated[..19], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var zoneName = updated.Length > 19 ? updated[19..].Trim() : string.Empty;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneName, out var zone))
            zone = TimeZoneInfo.Utc;
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
