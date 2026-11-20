namespace RequirementStories.Infrastructure;

// FR-SRC-05, FR-SRC-09: the Confluence MCP seam. ConfluenceMcpClient implements it over the stdio transport;
// tests use a fake, and NotConfiguredMcpClient fails clearly when no server is configured.
public interface IMcpClient
{
    Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct);

    // A26: asMarkdown false returns the storage format (used for the hash and sections); true returns Markdown.
    Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct);

    // FR-SRC-07, FR-SRC-10: whether a page lives in a space, answered from search metadata without reading the body.
    Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct);
}

// What a search returns: enough to list and plan a run, without the body.
public sealed record McpPageSummary(string PageId, string Title, string Url, DateTimeOffset LastModified);

// A full page. Body is storage format, or Markdown when requested. SpaceKey lets the source enforce the allow-list (FR-SRC-07).
public sealed record McpPage(string PageId, string SpaceKey, string Title, string Url, string Body, DateTimeOffset LastModified);

public sealed class NotConfiguredException(string message) : Exception(message);

// The stand-in used when ConfluenceCommand is empty: any call fails with a clear message (A11, FR-SRC-05).
public sealed class NotConfiguredMcpClient : IMcpClient
{
    private const string Message = "the Confluence MCP server is not configured (FR-SRC-05)";

    public Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct) =>
        throw new NotConfiguredException(Message);

    public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct) =>
        throw new NotConfiguredException(Message);

    public Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct) =>
        throw new NotConfiguredException(Message);
}
