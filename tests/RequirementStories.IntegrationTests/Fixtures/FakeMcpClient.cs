using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests.Fixtures;

// A Confluence tree in memory: nodes, their children, labels, attachments and file bytes.
public sealed class FakeMcpClient : IMcpClient
{
    public Dictionary<string, McpPage> Pages { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, McpNode> Nodes { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> ChildrenOf { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> LabelsOf { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<McpAttachment>> AttachmentsOf { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, byte[]> Downloads { get; } = new(StringComparer.Ordinal);
    public List<string> Downloaded { get; } = [];

    public Node Add(string id, string type, string title, string space, string? parent = null)
    {
        var node = new McpNode(id, type, title, $"https://example.invalid/wiki/spaces/{space}/pages/{id}", space);
        Nodes[id] = node;
        if (parent is not null)
            ChildrenOf.TryAdd(parent, []);
        if (parent is not null)
            ChildrenOf[parent].Add(id);
        return new Node(this, id);
    }

    public readonly record struct Node(FakeMcpClient Owner, string Id)
    {
        public Node WithBody(string markdown)
        {
            Owner.Pages[Id] = new McpPage(Id, Owner.Nodes[Id].SpaceKey, Owner.Nodes[Id].Title, Owner.Nodes[Id].Url, markdown, DateTimeOffset.UnixEpoch);
            return this;
        }

        public Node WithLabel(string label)
        {
            Owner.LabelsOf.TryAdd(Id, []);
            Owner.LabelsOf[Id].Add(label);
            return this;
        }

        public Node WithAttachment(string attachmentId, string name, long size, byte[] bytes)
        {
            Owner.AttachmentsOf.TryAdd(Id, []);
            Owner.AttachmentsOf[Id].Add(new McpAttachment(attachmentId, name, "application/octet-stream", size));
            Owner.Downloads[attachmentId] = bytes;
            return this;
        }
    }

    public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct) =>
        Task.FromResult(Pages.TryGetValue(pageId, out var page) ? page : throw new InvalidOperationException("no page " + pageId));

    public Task<IReadOnlyList<McpNode>> GetChildrenAsync(string parentId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<McpNode>>(
            ChildrenOf.TryGetValue(parentId, out var ids) ? ids.Select(i => Nodes[i]).ToList() : []);

    public Task<McpNode?> FindInSpaceAsync(string id, string spaceKey, CancellationToken ct) =>
        Task.FromResult(Nodes.TryGetValue(id, out var node) && node.SpaceKey == spaceKey ? node : null);

    public Task<IReadOnlyList<string>> GetLabelsAsync(string pageId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(LabelsOf.TryGetValue(pageId, out var labels) ? labels : []);

    public Task<IReadOnlyList<McpAttachment>> GetAttachmentsAsync(string contentId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<McpAttachment>>(AttachmentsOf.TryGetValue(contentId, out var list) ? list : []);

    public Task<byte[]> DownloadAttachmentAsync(string attachmentId, CancellationToken ct)
    {
        Downloaded.Add(attachmentId);
        return Task.FromResult(Downloads[attachmentId]);
    }
}
