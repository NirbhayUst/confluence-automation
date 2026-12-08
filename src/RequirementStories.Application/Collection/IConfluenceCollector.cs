namespace RequirementStories.Application.Collection;

// Reads everything under a Confluence root folder: subfolders, pages and attachments.
// Pages and attachments in a space that is not on the allow-list are never read.
public interface IConfluenceCollector
{
    Task<CollectedProject> CollectAsync(string spaceKey, string rootFolderId, CancellationToken ct);
}

// The collected project. Skipped lists what was left out and why (no page text).
public sealed record CollectedProject(
    string RootId,
    string RootTitle,
    IReadOnlyList<CollectedDocument> Documents,
    IReadOnlyList<SkippedItem> Skipped);

// One Confluence page. Markdown is the page body; Path is the folder chain from the root (for example "Functional/FD - Payment").
public sealed record CollectedDocument(
    string PageId,
    string Title,
    string Path,
    string Url,
    string Markdown,
    IReadOnlyList<CollectedFile> Files);

// An attachment downloaded from a page. Name carries the extension used to pick a parser.
public sealed record CollectedFile(string Name, byte[] Bytes);

// A page or attachment that was not read. Reason is a fixed short phrase.
public sealed record SkippedItem(string Path, string Reason);
