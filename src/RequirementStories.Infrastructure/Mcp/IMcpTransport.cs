namespace RequirementStories.Infrastructure;

// FR-SRC-08: the wire under the MCP client. stdio is the v0.9 transport; tests use an in-memory one.
public interface IMcpTransport : IAsyncDisposable
{
    Task SendLineAsync(string json, CancellationToken ct);
    Task<string?> ReadLineAsync(CancellationToken ct);
}
