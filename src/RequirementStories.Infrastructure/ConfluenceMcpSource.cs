using System.Text;
using RequirementStories.Application.Sources;

namespace RequirementStories.Infrastructure;

// FR-SRC-05, FR-SRC-06, FR-SRC-07, SPEC 8.5, A26: Confluence pages through an MCP server.
// The storage format gives the content hash and Sections[]. The text the summary reads (RawContent) is the storage
// format up to 20,000 characters, and the Markdown version above that.
// ContentHash covers the body only, so a title or URL change alone is not a content change.
public sealed class ConfluenceMcpSource(IMcpClient mcp, IDocumentReader reader, IReadOnlySet<string> allowedSpaces) : IRequirementSource
{
    // A26: storage text up to this many characters is sent as it is; longer pages are sent as Markdown.
    public const int RawStorageLimit = 20_000;

    public string Kind => "confluence";

    // FR-SRC-07: the space is checked before any call that lists its pages.
    public async Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct)
    {
        RequireAllowed(query.Root);
        var pages = await mcp.ListPagesAsync(query.Root, ct);
        return pages
            .Select(p => new SourceDescriptor(
                SourceId: p.PageId,
                RelativePath: p.Title,
                SizeBytes: 0,
                LastModified: p.LastModified,
                Type: "confluence",
                SkipReason: null))
            .OrderBy(d => d.SourceId, StringComparer.Ordinal)
            .ToList();
    }

    // Review focus 3, as far as a bare page id allows: the space is known only after the page is read, so a page
    // outside the allow-list is read, rejected, and its body is discarded. The list and URL paths check first.
    public async Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct)
    {
        var page = await mcp.GetPageAsync(sourceId, asMarkdown: false, ct);
        RequireAllowed(page.SpaceKey);

        var storageBytes = Encoding.UTF8.GetBytes(page.Body);
        var parsed = await reader.ParseBytesAsync(storageBytes, ".html", ct);
        var item = Normalizer.Build(
            page.PageId, page.Url, "confluence", parsed.ContentHash, parsed.Parsed, page.Title, DateTimeOffset.UtcNow);

        var raw = page.Body.Length <= RawStorageLimit
            ? page.Body
            : (await mcp.GetPageAsync(sourceId, asMarkdown: true, ct)).Body;
        return item with { RawContent = raw };
    }

    private void RequireAllowed(string spaceKey)
    {
        if (!allowedSpaces.Contains(spaceKey))
            throw new SourceValidationException("space is not on the allow-list (FR-SRC-07)");
    }
}
