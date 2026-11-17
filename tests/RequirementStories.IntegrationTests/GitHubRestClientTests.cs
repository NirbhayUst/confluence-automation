using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Application.Publishing;
using RequirementStories.Infrastructure;
using RequirementStories.IntegrationTests.Fixtures;

namespace RequirementStories.IntegrationTests;

// FR-GH-01, FR-GH-02, FR-GH-04, FR-GH-05: the commit is built from blobs, a tree, and a commit, then the branch ref moves.
public class GitHubRestClientTests
{
    private const string Repo = "example/brain";

    [Fact]
    public async Task Commit_builds_blobs_tree_and_commit_then_moves_the_branch()
    {
        var handler = new ScriptedHttpHandler(
            ScriptedHttpHandler.Json("""{"object":{"sha":"head1"}}"""),          // GET ref
            ScriptedHttpHandler.Json("""{"tree":{"sha":"tree1"}}"""),            // GET commit
            ScriptedHttpHandler.Json("""{"sha":"blob1"}"""),                     // POST blob 1
            ScriptedHttpHandler.Json("""{"sha":"blob2"}"""),                     // POST blob 2
            ScriptedHttpHandler.Json("""{"sha":"tree2"}"""),                     // POST tree
            ScriptedHttpHandler.Json("""{"sha":"commit1"}"""),                   // POST commit
            ScriptedHttpHandler.Json("""{}"""));                                 // PATCH ref
        var client = Client(handler);

        await client.CommitFilesAsync(
            "sdd/job1/aaaa1111",
            [new RenderedFile("brain/userstories/auth/a.md", "A", "h1"), new RenderedFile("brain/userstories/auth/b.md", "B", "h2")],
            "docs(stories): 1 stories from 1 requirement docs [job job1]",
            CancellationToken.None);

        handler.Requests.Select(r => $"{r.Method} {r.RequestUri!.AbsolutePath}")
            .Should().Equal(
                "GET /repos/example/brain/git/ref/heads/sdd%2Fjob1%2Faaaa1111",
                "GET /repos/example/brain/git/commits/head1",
                "POST /repos/example/brain/git/blobs",
                "POST /repos/example/brain/git/blobs",
                "POST /repos/example/brain/git/trees",
                "POST /repos/example/brain/git/commits",
                "PATCH /repos/example/brain/git/refs/heads/sdd%2Fjob1%2Faaaa1111");

        var commitBody = JsonNode.Parse(handler.Bodies[5])!;
        commitBody["message"]!.GetValue<string>().Should().Be("docs(stories): 1 stories from 1 requirement docs [job job1]");
        commitBody["parents"]!.AsArray()[0]!.GetValue<string>().Should().Be("head1");
        JsonNode.Parse(handler.Bodies[6])!["sha"]!.GetValue<string>().Should().Be("commit1");
    }

    [Fact]
    public async Task Missing_file_on_branch_is_reported_as_null()
    {
        var handler = new ScriptedHttpHandler(ScriptedHttpHandler.NotFound());
        var client = Client(handler);

        var content = await client.GetFileContentAsync("brain/userstories/auth/a.md", "main", CancellationToken.None);

        content.Should().BeNull();
    }

    [Fact]
    public async Task Existing_file_content_is_decoded()
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("hello"));
        var handler = new ScriptedHttpHandler(ScriptedHttpHandler.Json($$"""{"content":"{{encoded}}"}"""));
        var client = Client(handler);

        var content = await client.GetFileContentAsync("brain/userstories/auth/a.md", "main", CancellationToken.None);

        content.Should().Be("hello");
    }

    private static GitHubRestClient Client(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com") }, Repo);
}
