namespace RequirementStories.Infrastructure;

// FR-SRC-05, A11: the Confluence MCP seam. v1 ships no live connection; tests use a fake.
public interface IMcpClient
{
    Task<IReadOnlyList<McpPage>> ListPagesAsync(string space, CancellationToken ct);
    Task<McpPage> GetPageAsync(string pageId, CancellationToken ct);
}

// Body is the page's HTML storage format.
public sealed record McpPage(string PageId, string Title, string Url, string Body, DateTimeOffset LastModified);

public sealed class NotConfiguredException(string message) : Exception(message);

// The v1 stand-in: any call fails with a clear message until the MCP server is configured (A11).
public sealed class NotConfiguredMcpClient : IMcpClient
{
    private const string Message = "the Confluence MCP server is not configured (FR-SRC-05, A11)";

    public Task<IReadOnlyList<McpPage>> ListPagesAsync(string space, CancellationToken ct) =>
        throw new NotConfiguredException(Message);

    public Task<McpPage> GetPageAsync(string pageId, CancellationToken ct) =>
        throw new NotConfiguredException(Message);
}
