using FluentAssertions;
using RequirementStories.Application.Sources;
using RequirementStories.ContractTests.Fakes;
using RequirementStories.Infrastructure;
using RequirementStories.Parsing;

namespace RequirementStories.ContractTests;

// FR-SRC-05, FR-SRC-06, FR-SRC-07, SPEC 8.5, A26, scenario 8: a Confluence page and a local file with the same content
// produce the same structure; the allow-list is enforced; long pages are summarised from Markdown.
public class ConfluenceMcpSourceContractTests : IDisposable
{
    private const string Body = "<h1>Login</h1><p>Users sign in.</p><h2>Password reset</h2><p>Reset by email.</p>";
    private const string Space = "DEMO";

    private static readonly IReadOnlySet<string> Allowed = new HashSet<string>(new[] { Space }, StringComparer.Ordinal);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rs-contract-" + Guid.NewGuid().ToString("N"));

    public ConfluenceMcpSourceContractTests() => Directory.CreateDirectory(Path.Combine(_dir, "requirements"));

    private static McpPage Page(string id, string body, string space = Space, string title = "Login", string url = "https://example.invalid/wiki/spaces/DEMO/pages/123") =>
        new(id, space, title, url, body, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task Same_pipeline_output_for_confluence_and_local()
    {
        var root = Path.Combine(_dir, "requirements");
        await File.WriteAllTextAsync(Path.Combine(root, "login.html"), Body);
        var local = new LocalFolderSource(new AllowedRootPolicy([root]), new DocumentParserRegistry(), root);
        var confluence = new ConfluenceMcpSource(new FakeMcpClient(Page("123", Body)), new DocumentParserRegistry(), Allowed);

        var fromLocal = await local.GetItemAsync("login.html", CancellationToken.None);
        var fromConfluence = await confluence.GetItemAsync("123", CancellationToken.None);

        fromConfluence.Sections.Should().Equal(fromLocal.Sections);
        fromConfluence.PlainText.Should().Be(fromLocal.PlainText);
        fromConfluence.SourceType.Should().Be("confluence");
    }

    [Fact]
    public async Task Same_storage_body_gives_same_sections_as_a_local_html_file()
    {
        var root = Path.Combine(_dir, "requirements");
        await File.WriteAllTextAsync(Path.Combine(root, "login.html"), Body);
        var local = new LocalFolderSource(new AllowedRootPolicy([root]), new DocumentParserRegistry(), root);
        var confluence = new ConfluenceMcpSource(new FakeMcpClient(Page("123", Body)), new DocumentParserRegistry(), Allowed);

        var fromLocal = await local.GetItemAsync("login.html", CancellationToken.None);
        var fromConfluence = await confluence.GetItemAsync("123", CancellationToken.None);

        fromConfluence.Sections.Should().Equal(fromLocal.Sections);
    }

    [Fact]
    public async Task Content_hash_uses_the_body_not_the_metadata()
    {
        var first = Page("123", Body);
        var renamed = first with { Title = "Login (renamed)", Url = "https://example.invalid/b", LastModified = DateTimeOffset.UtcNow };
        var edited = first with { Body = Body + "<p>New line.</p>" };

        var a = await new ConfluenceMcpSource(new FakeMcpClient(first), new DocumentParserRegistry(), Allowed).GetItemAsync("123", CancellationToken.None);
        var b = await new ConfluenceMcpSource(new FakeMcpClient(renamed), new DocumentParserRegistry(), Allowed).GetItemAsync("123", CancellationToken.None);
        var c = await new ConfluenceMcpSource(new FakeMcpClient(edited), new DocumentParserRegistry(), Allowed).GetItemAsync("123", CancellationToken.None);

        a.ContentHash.Should().Be(b.ContentHash);
        a.ContentHash.Should().NotBe(c.ContentHash);
    }

    [Fact]
    public async Task List_rejects_space_not_on_allow_list()
    {
        var source = new ConfluenceMcpSource(new FakeMcpClient(Page("123", Body)), new DocumentParserRegistry(), Allowed);

        var act = () => source.ListItemsAsync(new SourceQuery("OTHER"), CancellationToken.None);

        await act.Should().ThrowAsync<SourceValidationException>().WithMessage("*allow-list*");
    }

    [Fact]
    public async Task Get_rejects_page_whose_space_is_not_allowed()
    {
        var source = new ConfluenceMcpSource(new FakeMcpClient(Page("123", Body, space: "OTHER")), new DocumentParserRegistry(), Allowed);

        var act = () => source.GetItemAsync("123", CancellationToken.None);

        await act.Should().ThrowAsync<SourceValidationException>().WithMessage("*allow-list*");
    }

    [Fact]
    public async Task Short_storage_text_is_the_raw_content()
    {
        var source = new ConfluenceMcpSource(new FakeMcpClient(Page("123", Body)), new DocumentParserRegistry(), Allowed);

        var item = await source.GetItemAsync("123", CancellationToken.None);

        item.RawContent.Should().Be(Body);
    }

    [Fact]
    public async Task Storage_text_over_20000_characters_uses_the_markdown_body()
    {
        var big = "<p>" + new string('x', 20_001) + "</p>";
        var fake = new FakeMcpClient(Page("123", big));
        fake.MarkdownBodies["123"] = "# Big page\n\nMarkdown text.";
        var source = new ConfluenceMcpSource(fake, new DocumentParserRegistry(), Allowed);

        var item = await source.GetItemAsync("123", CancellationToken.None);

        item.RawContent.Should().Be("# Big page\n\nMarkdown text.");
        fake.MarkdownRequests.Should().Equal("123");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
