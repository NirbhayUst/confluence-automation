using FluentAssertions;
using RequirementStories.Application.Publishing;
using RequirementStories.UnitTests.Fakes;

namespace RequirementStories.UnitTests;

// FR-GH-02..07, FR-OUT-02: one branch and one pull request per source document; never a merge; atomic per document.
public class BrainPublisherTests
{
    private const string JobId = "job1";

    private static DocumentFiles Doc(string shortId, string title = "Login") => new(
        SourceId: $"docs/{shortId}.md",
        ShortSourceId: shortId,
        SourceTitle: title,
        SourceHash: "hash-" + shortId,
        StoryCount: 1,
        Files: [new RenderedFile($"userstories/auth/{shortId}.md", $"content {shortId}", "h-" + shortId)]);

    private static PublishOptions Options() => new(Repo: "example/brain", BaseBranch: "main", JobId: JobId);

    [Fact]
    public async Task Failure_on_second_document_keeps_first_pr_and_removes_second_branch()
    {
        var github = new FakeGitHub();
        github.FailCommitsForBranchesContaining.Add("bbbb2222");
        var publisher = new BrainPublisher(github);

        var results = await publisher.PublishAsync(
            [Doc("aaaa1111"), Doc("bbbb2222"), Doc("cccc3333")], Options(), CancellationToken.None);

        results.Select(r => r.Succeeded).Should().Equal(true, false, true);
        results[0].PullRequestUrl.Should().NotBeNullOrWhiteSpace();
        results[2].PullRequestUrl.Should().NotBeNullOrWhiteSpace();
        github.DeletedBranches.Should().Contain($"sdd/{JobId}/bbbb2222");
        github.DeletedBranches.Should().NotContain($"sdd/{JobId}/aaaa1111");
        results[1].Error.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Unchanged_document_creates_no_branch_or_pr()
    {
        var github = new FakeGitHub();
        github.MainFiles["brain/userstories/auth/aaaa1111.md"] = "content aaaa1111";
        var publisher = new BrainPublisher(github);

        var results = await publisher.PublishAsync([Doc("aaaa1111")], Options(), CancellationToken.None);

        results[0].Succeeded.Should().BeTrue();
        results[0].Unchanged.Should().BeTrue();
        results[0].Branch.Should().BeNull();
        results[0].PullRequestUrl.Should().BeNull();
        github.CreatedBranches.Should().BeEmpty();
        github.PullRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task Lists_older_open_pr_for_same_file_as_superseded()
    {
        var github = new FakeGitHub();
        github.OpenPullRequestsByPath["brain/userstories/auth/aaaa1111.md"] = ["https://github.com/example/brain/pull/7"];
        var publisher = new BrainPublisher(github);

        var results = await publisher.PublishAsync([Doc("aaaa1111")], Options(), CancellationToken.None);

        results[0].SupersededPullRequests.Should().Equal("https://github.com/example/brain/pull/7");
        github.ClosedPullRequests.Should().BeEmpty("the application never closes older PRs");
    }

    [Fact]
    public async Task Never_merges_and_only_commits_to_document_branches()
    {
        var github = new FakeGitHub();
        var publisher = new BrainPublisher(github);

        await publisher.PublishAsync([Doc("aaaa1111"), Doc("bbbb2222")], Options(), CancellationToken.None);

        github.MergeAttempts.Should().BeEmpty();
        github.Commits.Should().OnlyContain(c => c.Branch.StartsWith($"sdd/{JobId}/", StringComparison.Ordinal));
        github.Commits.Should().OnlyContain(c => c.Branch != "main");
    }

    [Fact]
    public async Task Commit_message_format_matches_spec()
    {
        var github = new FakeGitHub();
        var publisher = new BrainPublisher(github);

        await publisher.PublishAsync([Doc("aaaa1111")], Options(), CancellationToken.None);

        github.Commits.Should().ContainSingle()
            .Which.Message.Should().Be($"docs(stories): 1 stories from 1 requirement docs [job {JobId}]");
    }
}
