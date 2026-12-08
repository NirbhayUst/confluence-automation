using RequirementStories.Application.Sources;
using RequirementStories.Application.Collection;

namespace RequirementStories.Infrastructure;

// Walks a Confluence root folder: every subfolder, every child page (pages can have children too), and the
// attachments of each page. Nodes labelled "superseded" or "archive" are skipped with their whole subtree.
// Attachments are read only when their type is one the parsers handle; images are listed as skipped.
public sealed class ConfluenceCollector(IMcpClient mcp, IReadOnlySet<string> allowedSpaces) : IConfluenceCollector
{
    public const string SupersededLabel = "superseded";
    public const string ArchiveLabel = "archive";

    // The same limit the parsers enforce (SPEC section 12, item 5): 25 MB per file.
    public const long MaxAttachmentBytes = 25L * 1024 * 1024;

    private static readonly HashSet<string> ReadableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".pdf", ".html", ".md", ".txt",
    };

    public async Task<CollectedProject> CollectAsync(string spaceKey, string rootFolderId, CancellationToken ct)
    {
        if (!allowedSpaces.Contains(spaceKey))
            throw new SourceValidationException("space is not on the allow-list");

        var root = await mcp.FindInSpaceAsync(rootFolderId, spaceKey, ct)
            ?? throw new SourceValidationException("the root folder is not in the space named in its URL");

        var documents = new List<CollectedDocument>();
        var skipped = new List<SkippedItem>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { root.Id };

        // Each queue entry is a child node and the folder path it sits under (the root is not part of the path).
        var queue = new Queue<(McpNode Node, string Path)>();
        foreach (var child in await mcp.GetChildrenAsync(root.Id, ct))
            queue.Enqueue((child, child.Title));

        while (queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (node, path) = queue.Dequeue();
            if (!visited.Add(node.Id))
                continue;

            if (!string.Equals(node.SpaceKey, spaceKey, StringComparison.Ordinal))
            {
                skipped.Add(new SkippedItem(path, "outside the root space"));
                continue;
            }

            var labels = await mcp.GetLabelsAsync(node.Id, ct);
            if (labels.Any(l => l.Equals(SupersededLabel, StringComparison.OrdinalIgnoreCase)
                              || l.Equals(ArchiveLabel, StringComparison.OrdinalIgnoreCase)))
            {
                skipped.Add(new SkippedItem(path, "labelled superseded or archive"));
                continue;
            }

            if (node.Type == "folder")
            {
                foreach (var child in await mcp.GetChildrenAsync(node.Id, ct))
                    queue.Enqueue((child, $"{path}/{child.Title}"));
                continue;
            }

            var page = await mcp.GetPageAsync(node.Id, asMarkdown: true, ct);
            var files = new List<CollectedFile>();
            foreach (var attachment in await mcp.GetAttachmentsAsync(node.Id, ct))
            {
                var extension = Path.GetExtension(attachment.Name);
                if (!ReadableExtensions.Contains(extension))
                {
                    skipped.Add(new SkippedItem($"{path}/{attachment.Name}", "attachment type not read"));
                    continue;
                }
                if (attachment.SizeBytes > MaxAttachmentBytes)
                {
                    skipped.Add(new SkippedItem($"{path}/{attachment.Name}", "attachment over the size limit"));
                    continue;
                }
                files.Add(new CollectedFile(attachment.Name, await mcp.DownloadAttachmentAsync(attachment.Id, ct)));
            }

            documents.Add(new CollectedDocument(node.Id, page.Title, path, page.Url, page.Body, files));

            // A page can have child pages of its own.
            foreach (var child in await mcp.GetChildrenAsync(node.Id, ct))
                queue.Enqueue((child, $"{path}/{child.Title}"));
        }

        return new CollectedProject(
            RootId: root.Id,
            RootTitle: root.Title,
            Documents: documents.OrderBy(d => d.Path, StringComparer.Ordinal).ToList(),
            Skipped: skipped.OrderBy(s => s.Path, StringComparer.Ordinal).ToList());
    }
}
