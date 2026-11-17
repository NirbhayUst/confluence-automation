using System.Text;
using RequirementStories.Application.Sources;

namespace RequirementStories.Infrastructure;

// FR-SRC-05, FR-SRC-06, SPEC 8.5: Confluence pages through an MCP server. Same parser and normalizer as HTML files.
// ContentHash covers the body only, so a title or URL change alone is not a content change.
public sealed class ConfluenceMcpSource(IMcpClient mcp, IDocumentReader reader) : IRequirementSource
{
    public string Kind => "confluence";

    public async Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct)
    {
        var pages = await mcp.ListPagesAsync(query.Root, ct);
        return pages
            .Select(p => new SourceDescriptor(
                SourceId: p.PageId,
                RelativePath: p.Title,
                SizeBytes: Encoding.UTF8.GetByteCount(p.Body),
                LastModified: p.LastModified,
                Type: "confluence",
                SkipReason: null))
            .OrderBy(d => d.SourceId, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct)
    {
        var page = await mcp.GetPageAsync(sourceId, ct);
        var parsed = await reader.ParseBytesAsync(Encoding.UTF8.GetBytes(page.Body), ".html", ct);
        return Normalizer.Build(
            page.PageId, page.Url, "confluence", parsed.ContentHash, parsed.Parsed,
            page.Title, DateTimeOffset.UtcNow);
    }
}
