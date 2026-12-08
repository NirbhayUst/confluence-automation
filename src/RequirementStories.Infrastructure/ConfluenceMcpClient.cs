using System.Globalization;
using System.Text.Json.Nodes;

namespace RequirementStories.Infrastructure;

// Maps the mcp-atlassian tools onto IMcpClient. Tool names and argument names come from the server's own tools/list.
// Search is capped at 50 results and has no paging parameter, so a full result is an error, not a silent cut.
public sealed class ConfluenceMcpClient(StdioMcpClient mcp) : IMcpClient, IAsyncDisposable
{
    public const int SearchLimit = 50;

    // Disposing the client stops the server process.
    public async ValueTask DisposeAsync() => await mcp.DisposeAsync();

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

    // CQL "parent = id" returns the direct children of a page or folder, recursively only one level down.
    public async Task<IReadOnlyList<McpNode>> GetChildrenAsync(string parentId, CancellationToken ct)
    {
        var nodes = await SearchAsync($"parent = {parentId}", ct);
        if (nodes.Count >= SearchLimit)
            throw new McpToolException($"a folder has {SearchLimit} or more direct children; listing is capped at {SearchLimit}");
        return nodes;
    }

    // Search by id and space. A folder and a page both match; the space must match or the node is not returned.
    public async Task<McpNode?> FindInSpaceAsync(string id, string spaceKey, CancellationToken ct)
    {
        var nodes = await SearchAsync($"id = {id} AND space = \"{spaceKey}\"", ct);
        return nodes.FirstOrDefault(n => n.Id == id && n.SpaceKey == spaceKey);
    }

    public async Task<IReadOnlyList<string>> GetLabelsAsync(string pageId, CancellationToken ct)
    {
        var text = await mcp.CallToolAsync("confluence_get_labels", new JsonObject { ["page_id"] = pageId }, ct);
        var node = JsonNode.Parse(text);
        var array = node as JsonArray ?? node?["labels"]?.AsArray() ?? [];
        return array
            .Select(item => item is JsonObject o ? o["name"]?.GetValue<string>() : item?.GetValue<string>())
            .OfType<string>()
            .ToList();
    }

    // Unverified against a real attachment: the response shape is read defensively. See the notes in the plan.
    public async Task<IReadOnlyList<McpAttachment>> GetAttachmentsAsync(string contentId, CancellationToken ct)
    {
        var args = new JsonObject { ["content_id"] = contentId, ["start"] = 0, ["limit"] = 50 };
        var text = await mcp.CallToolAsync("confluence_get_attachments", args, ct);
        var root = JsonNode.Parse(text);
        var array = root as JsonArray ?? root?["attachments"]?.AsArray() ?? [];

        return array.OfType<JsonObject>()
            .Select(a => new McpAttachment(
                Id: (a["id"] ?? a["attachment_id"])?.ToString() ?? string.Empty,
                Name: (a["title"] ?? a["name"] ?? a["filename"])?.ToString() ?? string.Empty,
                MediaType: (a["media_type"] ?? a["mediaType"])?.ToString() ?? string.Empty,
                SizeBytes: ParseSize(a["file_size"] ?? a["fileSize"])))
            .Where(a => a.Id.Length > 0 && a.Name.Length > 0)
            .ToList();
    }

    // Unverified: the download result is expected to carry the file as base64 under "content_base64" or "content".
    public async Task<byte[]> DownloadAttachmentAsync(string attachmentId, CancellationToken ct)
    {
        var text = await mcp.CallToolAsync("confluence_download_attachment", new JsonObject { ["attachment_id"] = attachmentId }, ct);
        var node = JsonNode.Parse(text) as JsonObject;
        var encoded = node?["content_base64"]?.GetValue<string>() ?? node?["content"]?.GetValue<string>();
        if (encoded is null)
            throw new McpToolException("the attachment download did not return file content in a recognised format");
        return Convert.FromBase64String(encoded);
    }

    private async Task<IReadOnlyList<McpNode>> SearchAsync(string cql, CancellationToken ct)
    {
        var args = new JsonObject { ["query"] = cql, ["limit"] = SearchLimit };
        var text = await mcp.CallToolAsync("confluence_search", args, ct);
        var items = JsonNode.Parse(text)?.AsArray() ?? [];
        return items.OfType<JsonObject>()
            .Select(item => new McpNode(
                Id: item["id"]!.GetValue<string>(),
                Type: item["type"]?.GetValue<string>() ?? "page",
                Title: item["title"]?.GetValue<string>() ?? string.Empty,
                Url: item["url"]?.GetValue<string>() ?? string.Empty,
                SpaceKey: item["space"]?["key"]?.GetValue<string>() ?? string.Empty))
            .ToList();
    }

    private static long ParseSize(JsonNode? node) =>
        node is null ? 0 : long.TryParse(node.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) ? size : 0;

    // The server writes "2026-11-19 13:10:29 India Standard Time". The first 19 characters are local time; the
    // trailing zone name gives the offset. An unknown zone name falls back to UTC.
    public static DateTimeOffset ParseUpdated(string updated)
    {
        var local = DateTime.ParseExact(updated[..19], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var zoneName = updated.Length > 19 ? updated[19..].Trim() : string.Empty;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneName, out var zone))
            zone = TimeZoneInfo.Utc;
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
