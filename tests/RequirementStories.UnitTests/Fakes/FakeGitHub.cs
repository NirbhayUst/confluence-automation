using System.Net;
using RequirementStories.Application.Publishing;

namespace RequirementStories.UnitTests.Fakes;

// In-memory stand-in for the GitHub REST client. Records every call so tests can prove what was and was not done.
public sealed class FakeGitHub : IGitHubClient
{
    public Dictionary<string, string> MainFiles { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> OpenPullRequestsByPath { get; } = new(StringComparer.Ordinal);
    public List<string> CreatedBranches { get; } = [];
    public List<string> DeletedBranches { get; } = [];
    public List<(string Branch, string Message, List<string> Paths)> Commits { get; } = [];
    public List<(string Head, string Base, string Url)> PullRequests { get; } = [];
    public List<string> MergeAttempts { get; } = [];
    public List<string> ClosedPullRequests { get; } = [];

    // Any commit to a branch whose name contains one of these fails, to simulate an API failure.
    public List<string> FailCommitsForBranchesContaining { get; } = [];

    private int _prCounter;

    public Task<string?> GetFileContentAsync(string path, string branch, CancellationToken ct) =>
        Task.FromResult(MainFiles.TryGetValue(path, out var content) ? content : null);

    public Task<string> GetBranchHeadShaAsync(string branch, CancellationToken ct) =>
        Task.FromResult("sha-of-" + branch);

    public Task CreateBranchAsync(string branch, string fromSha, CancellationToken ct)
    {
        CreatedBranches.Add(branch);
        return Task.CompletedTask;
    }

    public Task CommitFilesAsync(string branch, IReadOnlyList<RenderedFile> files, string message, CancellationToken ct)
    {
        if (FailCommitsForBranchesContaining.Any(branch.Contains))
            throw new HttpRequestException("simulated commit failure", null, HttpStatusCode.InternalServerError);
        Commits.Add((branch, message, files.Select(f => f.RelativePath).ToList()));
        return Task.CompletedTask;
    }

    public Task<string> CreatePullRequestAsync(string head, string baseBranch, string title, string body, CancellationToken ct)
    {
        var url = $"https://github.com/example/brain/pull/{++_prCounter}";
        PullRequests.Add((head, baseBranch, url));
        return Task.FromResult(url);
    }

    public Task DeleteBranchAsync(string branch, CancellationToken ct)
    {
        DeletedBranches.Add(branch);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> OpenPullRequestsTouchingAsync(string path, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(
            OpenPullRequestsByPath.TryGetValue(path, out var urls) ? urls : []);
}
