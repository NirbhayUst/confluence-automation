using System.Text;
using FluentAssertions;
using RequirementStories.Application.Sources;
using RequirementStories.IntegrationTests.Fixtures;
using RequirementStories.Parsing;

namespace RequirementStories.IntegrationTests;

// FR-PRS-01, FR-PRS-02, FR-PRS-04, FR-PRS-05, FR-SRC-03: per-type parsing into sections.
public class DocumentParserTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rs-parse-" + Guid.NewGuid().ToString("N"));
    private readonly DocumentParserRegistry _registry = new();

    public DocumentParserTests() => Directory.CreateDirectory(_dir);

    private async Task<ParsedFile> ParseBytes(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        await File.WriteAllBytesAsync(path, bytes);
        return await _registry.ParseFileAsync(path, CancellationToken.None);
    }

    [Fact]
    public async Task Docx_headings_become_sections()
    {
        var parsed = await ParseBytes("login.docx", SyntheticDocuments.Docx(
            ("Heading1", "Login"),
            ("", "Users sign in."),
            ("Heading2", "Password reset"),
            ("", "Reset by email.")));

        parsed.Parsed.Sections.Should().Equal(
            new Section("Login", "Users sign in."),
            new Section("Password reset", "Reset by email."));
        parsed.Parsed.Title.Should().Be("Login");
        parsed.ContentHash.Should().HaveLength(64);
    }

    [Fact]
    public async Task Pdf_text_is_extracted()
    {
        var parsed = await ParseBytes("login.pdf", SyntheticDocuments.Pdf("Login requirement"));

        parsed.Parsed.Sections.Should().NotBeEmpty();
        parsed.Parsed.Sections.Select(s => s.Text).Should().Contain(t => t.Contains("Login requirement"));
    }

    [Fact]
    public async Task Html_headings_become_sections()
    {
        var html = "<html><body><h1>Login</h1><p>Users sign in.</p><h2>Password reset</h2><ul><li>Reset by email.</li></ul></body></html>";
        var parsed = await ParseBytes("login.html", Encoding.UTF8.GetBytes(html));

        parsed.Parsed.Sections.Should().HaveCount(2);
        parsed.Parsed.Sections[0].Heading.Should().Be("Login");
        parsed.Parsed.Sections[1].Text.Should().Contain("Reset by email.");
    }

    [Fact]
    public async Task Markdown_headings_sections_and_images_are_counted()
    {
        var md = "# Login\nUsers sign in.\n![diagram](img.png)\n## Password reset\nReset by email.\n";
        var parsed = await ParseBytes("login.md", Encoding.UTF8.GetBytes(md));

        parsed.Parsed.Sections.Should().HaveCount(2);
        parsed.Parsed.Sections[0].Heading.Should().Be("Login");
        parsed.Parsed.ImagesOmitted.Should().Be(1);
        parsed.Parsed.Sections[0].Text.Should().NotContain("img.png");
    }

    [Fact]
    public async Task Txt_is_one_section()
    {
        var parsed = await ParseBytes("notes.txt", Encoding.UTF8.GetBytes("Users sign in.\nReset by email."));

        parsed.Parsed.Sections.Should().HaveCount(1);
        parsed.Parsed.Sections[0].Text.Should().Contain("Reset by email.");
    }

    [Fact]
    public async Task Corrupt_docx_raises_parse_error_without_content()
    {
        var act = () => ParseBytes("broken.docx", Encoding.ASCII.GetBytes("not a zip file"));

        var error = await act.Should().ThrowAsync<DocumentParseException>();
        error.Which.Message.Should().NotContain("not a zip file");
    }

    [Fact]
    public async Task File_over_25_mb_is_rejected()
    {
        var path = Path.Combine(_dir, "huge.txt");
        await File.WriteAllBytesAsync(path, new byte[DocumentParserRegistry.MaxFileBytes + 1]);

        var act = () => _registry.ParseFileAsync(path, CancellationToken.None);

        await act.Should().ThrowAsync<DocumentParseException>().WithMessage("*25 MB*");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
