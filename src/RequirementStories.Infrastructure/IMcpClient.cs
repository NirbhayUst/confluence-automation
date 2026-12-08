namespace RequirementStories.Infrastructure;

// The Confluence seam over MCP (mcp-atlassian, read-only). ConfluenceMcpClient implements it over the stdio transport;
// tests use a fake, and NotConfiguredMcpClient fails clearly when no server is configured.
public interface IMcpClient
{
    // A page's body: Markdown when asMarkdown is true, storage format otherwise.
    Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct);

    // Direct children of a page or folder, pages and folders alike.
    Task<IReadOnlyList<McpNode>> GetChildrenAsync(string parentId, CancellationToken ct);

    // The node with this id when it lives in the given space; null when it does not exist there.
    Task<McpNode?> FindInSpaceAsync(string id, string spaceKey, CancellationToken ct);

    Task<IReadOnlyList<string>> GetLabelsAsync(string pageId, CancellationToken ct);

    Task<IReadOnlyList<McpAttachment>> GetAttachmentsAsync(string contentId, CancellationToken ct);

    Task<byte[]> DownloadAttachmentAsync(string attachmentId, CancellationToken ct);
}

// A page or folder as search returns it. Type is "page" or "folder".
public sealed record McpNode(string Id, string Type, string Title, string Url, string SpaceKey);

// A full page. Body is storage format, or Markdown when requested.
public sealed record McpPage(string PageId, string SpaceKey, string Title, string Url, string Body, DateTimeOffset LastModified);

// An attachment on a page.
public sealed record McpAttachment(string Id, string Name, string MediaType, long SizeBytes);

public sealed class NotConfiguredException(string message) : Exception(message);

// The stand-in used when ConfluenceCommand is empty: any call fails with a clear message.
public sealed class NotConfiguredMcpClient : IMcpClient
{
    private const string Message = "the Confluence MCP server is not configured";

    public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct) => throw new NotConfiguredException(Message);
    public Task<IReadOnlyList<McpNode>> GetChildrenAsync(string parentId, CancellationToken ct) => throw new NotConfiguredException(Message);
    public Task<McpNode?> FindInSpaceAsync(string id, string spaceKey, CancellationToken ct) => throw new NotConfiguredException(Message);
    public Task<IReadOnlyList<string>> GetLabelsAsync(string pageId, CancellationToken ct) => throw new NotConfiguredException(Message);
    public Task<IReadOnlyList<McpAttachment>> GetAttachmentsAsync(string contentId, CancellationToken ct) => throw new NotConfiguredException(Message);
    public Task<byte[]> DownloadAttachmentAsync(string attachmentId, CancellationToken ct) => throw new NotConfiguredException(Message);
}
