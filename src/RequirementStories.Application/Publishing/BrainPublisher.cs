using RequirementStories.Application.Sources;

namespace RequirementStories.Application.Publishing;

// FR-GH-02..07: a document's files go into one commit on its own branch, opened as a pull request into the base branch.
public interface IBrainPublisher
{
    Task<IReadOnlyList<DocumentPublication>> PublishAsync(
        IReadOnlyList<DocumentFiles> documents, PublishOptions options, CancellationToken ct);
}

// One source document's output. Files use paths relative to the brain/ folder.
public sealed record DocumentFiles(
    string SourceId,
    string ShortSourceId,
    string SourceTitle,
    string SourceHash,
    int StoryCount,
    IReadOnlyList<RenderedFile> Files);

public sealed record PublishOptions(string Repo, string BaseBranch, string JobId);

// FR-GH-02: the result for one document. Unchanged means no branch and no PR were made (FR-GH-06).
public sealed record DocumentPublication(
    string SourceId,
    bool Succeeded,
    bool Unchanged,
    string? Branch,
    string? PullRequestUrl,
    IReadOnlyList<string> SupersededPullRequests,
    string? Error);

// The GitHub seam. The REST client implements it in Infrastructure; tests use a fake.
// Deliberately has no merge operation: the application never merges (FR-GH-03).
public interface IGitHubClient
{
    Task<string?> GetFileContentAsync(string path, string branch, CancellationToken ct);
    Task<string> GetBranchHeadShaAsync(string branch, CancellationToken ct);
    Task CreateBranchAsync(string branch, string fromSha, CancellationToken ct);
    Task CommitFilesAsync(string branch, IReadOnlyList<RenderedFile> files, string message, CancellationToken ct);
    Task<string> CreatePullRequestAsync(string head, string baseBranch, string title, string body, CancellationToken ct);
    Task DeleteBranchAsync(string branch, CancellationToken ct);
    Task<IReadOnlyList<string>> OpenPullRequestsTouchingAsync(string path, CancellationToken ct);
}

// FR-GH-02..07: each document is independent. A failure removes that document's branch and does not stop the others.
public sealed class BrainPublisher(IGitHubClient github) : IBrainPublisher
{
    // SPEC 5.6 / 7.1: repository folder that holds the output.
    public const string BrainFolder = "brain";

    public async Task<IReadOnlyList<DocumentPublication>> PublishAsync(
        IReadOnlyList<DocumentFiles> documents, PublishOptions options, CancellationToken ct)
    {
        var results = new List<DocumentPublication>(documents.Count);
        foreach (var document in documents)
        {
            ct.ThrowIfCancellationRequested();
            results.Add(await PublishOneAsync(document, options, ct));
        }
        return results;
    }

    private async Task<DocumentPublication> PublishOneAsync(DocumentFiles document, PublishOptions options, CancellationToken ct)
    {
        var repoFiles = document.Files
            .Select(f => f with { RelativePath = $"{BrainFolder}/{f.RelativePath}" })
            .ToList();

        // FR-GH-06: a file whose content already matches the base branch needs no commit.
        var changed = new List<RenderedFile>();
        foreach (var file in repoFiles)
        {
            var existing = await github.GetFileContentAsync(file.RelativePath, options.BaseBranch, ct);
            if (existing != file.Content)
                changed.Add(file);
        }
        if (changed.Count == 0)
            return new DocumentPublication(document.SourceId, true, true, null, null, [], null);

        // A17: older open PRs for the same files are reported, never closed.
        var superseded = new List<string>();
        foreach (var file in changed)
            foreach (var url in await github.OpenPullRequestsTouchingAsync(file.RelativePath, ct))
                if (!superseded.Contains(url))
                    superseded.Add(url);

        var branch = $"sdd/{options.JobId}/{document.ShortSourceId}";
        var message = $"docs(stories): {document.StoryCount} stories from 1 requirement docs [job {options.JobId}]";
        var body = BuildPullRequestBody(document, options.JobId);
        try
        {
            var head = await github.GetBranchHeadShaAsync(options.BaseBranch, ct);
            await github.CreateBranchAsync(branch, head, ct);
            await github.CommitFilesAsync(branch, changed, message, ct);
            var url = await github.CreatePullRequestAsync(branch, options.BaseBranch, $"docs(stories): {document.SourceTitle}", body, ct);
            return new DocumentPublication(document.SourceId, true, false, branch, url, superseded, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // FR-GH-05: no partial branch is left behind. Cleanup is best effort.
            try { await github.DeleteBranchAsync(branch, CancellationToken.None); }
            catch (Exception) { /* the branch may never have been created */ }
            return new DocumentPublication(document.SourceId, false, false, null, null, superseded, "publication failed for this document");
        }
    }

    // FR-GH-07: the PR body lists the source document and the job.
    private static string BuildPullRequestBody(DocumentFiles document, string jobId) =>
        $"""
        | Source document | Hash | Job |
        |---|---|---|
        | {document.SourceId} | {document.SourceHash} | {jobId} |
        """;
}
