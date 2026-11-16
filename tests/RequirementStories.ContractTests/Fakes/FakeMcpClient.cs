using RequirementStories.Infrastructure;

namespace RequirementStories.ContractTests.Fakes;

// Stand-in for the Confluence MCP server (A11: fake-tested only in v1).
public sealed class FakeMcpClient(params McpPage[] pages) : IMcpClient
{
    private readonly Dictionary<string, McpPage> _pages = pages.ToDictionary(p => p.PageId, StringComparer.Ordinal);

    public Task<IReadOnlyList<McpPage>> ListPagesAsync(string space, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<McpPage>>(_pages.Values.ToList());

    public Task<McpPage> GetPageAsync(string pageId, CancellationToken ct) =>
        Task.FromResult(_pages[pageId]);
}
