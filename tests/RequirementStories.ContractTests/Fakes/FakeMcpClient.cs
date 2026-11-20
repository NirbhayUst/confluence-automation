using RequirementStories.Infrastructure;

namespace RequirementStories.ContractTests.Fakes;

// Stand-in for the Confluence MCP server. Pages are served in storage format; markdown bodies are served on request.
// Records which pages were asked for in Markdown, so tests can check the A26 routing.
public sealed class FakeMcpClient(params McpPage[] pages) : IMcpClient
{
    private readonly Dictionary<string, McpPage> _pages = pages.ToDictionary(p => p.PageId, StringComparer.Ordinal);

    public Dictionary<string, string> MarkdownBodies { get; } = new(StringComparer.Ordinal);
    public List<string> MarkdownRequests { get; } = [];

    public Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<McpPageSummary>>(_pages.Values
            .Where(p => p.SpaceKey == space)
            .Select(p => new McpPageSummary(p.PageId, p.Title, p.Url, p.LastModified))
            .ToList());

    public Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct) =>
        Task.FromResult(_pages.TryGetValue(pageId, out var p) && p.SpaceKey == space);

    public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct)
    {
        var page = _pages[pageId];
        if (!asMarkdown)
            return Task.FromResult(page);

        MarkdownRequests.Add(pageId);
        return Task.FromResult(page with { Body = MarkdownBodies.TryGetValue(pageId, out var md) ? md : page.Body });
    }
}
