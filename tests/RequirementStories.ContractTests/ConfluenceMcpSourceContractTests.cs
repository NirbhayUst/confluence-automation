using FluentAssertions;
using RequirementStories.Application.Sources;
using RequirementStories.ContractTests.Fakes;
using RequirementStories.Infrastructure;
using RequirementStories.Parsing;

namespace RequirementStories.ContractTests;

// FR-SRC-05, FR-SRC-06, SPEC 8.5, scenario 8: a Confluence page and a local file with the same content produce the same structure.
public class ConfluenceMcpSourceContractTests : IDisposable
{
    private const string Body = "<h1>Login</h1><p>Users sign in.</p><h2>Password reset</h2><p>Reset by email.</p>";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rs-contract-" + Guid.NewGuid().ToString("N"));

    public ConfluenceMcpSourceContractTests() => Directory.CreateDirectory(Path.Combine(_dir, "requirements"));

    [Fact]
    public async Task Same_pipeline_output_for_confluence_and_local()
    {
        var root = Path.Combine(_dir, "requirements");
        await File.WriteAllTextAsync(Path.Combine(root, "login.html"), Body);
        var local = new LocalFolderSource(new AllowedRootPolicy([root]), new DocumentParserRegistry(), root);
        var page = new McpPage("123", "Login", "https://example.atlassian.net/wiki/x/123", Body, DateTimeOffset.UnixEpoch);
        var confluence = new ConfluenceMcpSource(new FakeMcpClient(page), new DocumentParserRegistry());

        var fromLocal = await local.GetItemAsync("login.html", CancellationToken.None);
        var fromConfluence = await confluence.GetItemAsync("123", CancellationToken.None);

        fromConfluence.Sections.Should().Equal(fromLocal.Sections);
        fromConfluence.PlainText.Should().Be(fromLocal.PlainText);
        fromConfluence.SourceType.Should().Be("confluence");
    }

    [Fact]
    public async Task Content_hash_uses_the_body_not_the_metadata()
    {
        var first = new McpPage("123", "Login", "https://example.atlassian.net/a", Body, DateTimeOffset.UnixEpoch);
        var renamed = first with { Title = "Login (renamed)", Url = "https://example.atlassian.net/b", LastModified = DateTimeOffset.UtcNow };
        var edited = first with { Body = Body + "<p>New line.</p>" };

        var a = await new ConfluenceMcpSource(new FakeMcpClient(first), new DocumentParserRegistry()).GetItemAsync("123", CancellationToken.None);
        var b = await new ConfluenceMcpSource(new FakeMcpClient(renamed), new DocumentParserRegistry()).GetItemAsync("123", CancellationToken.None);
        var c = await new ConfluenceMcpSource(new FakeMcpClient(edited), new DocumentParserRegistry()).GetItemAsync("123", CancellationToken.None);

        a.ContentHash.Should().Be(b.ContentHash);
        a.ContentHash.Should().NotBe(c.ContentHash);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
