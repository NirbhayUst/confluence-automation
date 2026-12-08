using System.Text;
using FluentAssertions;
using RequirementStories.Application.Sources;
using RequirementStories.Infrastructure;
using RequirementStories.IntegrationTests.Fixtures;

namespace RequirementStories.IntegrationTests.Confluence;

// The folder walk: subfolders, child pages, attachments, and the skips (superseded, other space, images, size).
public class ConfluenceCollectorTests
{
    private const string Space = "~ABC";
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { Space };

    private static FakeMcpClient Tree()
    {
        var mcp = new FakeMcpClient();
        mcp.Add("root", "folder", "CashPayment", Space);
        mcp.Add("functional", "folder", "Functional", Space, parent: "root");
        mcp.Add("fd", "page", "FD - Payment", Space, parent: "functional").WithBody("# FD\n\nPay by card.");
        mcp.Add("tech", "folder", "Technical Design", Space, parent: "root");
        mcp.Add("td", "page", "TD - Payment", Space, parent: "tech").WithBody("# TD\n\nUse a queue.")
            .WithAttachment("att-docx", "flow.docx", 1000, Encoding.UTF8.GetBytes("flow text"));
        mcp.Add("old", "page", "FD - Payment v1", Space, parent: "functional").WithBody("old").WithLabel("superseded");
        mcp.Add("old-child", "page", "Child of old", Space, parent: "old").WithBody("child of old");
        return mcp;
    }

    [Fact]
    public async Task Walks_folders_and_pages_and_builds_the_path()
    {
        var mcp = Tree();

        var project = await new ConfluenceCollector(mcp, Allowed).CollectAsync(Space, "root", CancellationToken.None);

        project.RootTitle.Should().Be("CashPayment");
        project.Documents.Select(d => d.Path).Should().Equal("Functional/FD - Payment", "Technical Design/TD - Payment");
    }

    [Fact]
    public async Task Superseded_page_is_skipped_together_with_its_children()
    {
        var project = await new ConfluenceCollector(Tree(), Allowed).CollectAsync(Space, "root", CancellationToken.None);

        project.Documents.Should().NotContain(d => d.PageId == "old" || d.PageId == "old-child");
        project.Skipped.Should().Contain(s => s.Path == "Functional/FD - Payment v1" && s.Reason.Contains("superseded"));
    }

    [Fact]
    public async Task Readable_attachment_is_downloaded_and_attached_to_its_page()
    {
        var mcp = Tree();

        var project = await new ConfluenceCollector(mcp, Allowed).CollectAsync(Space, "root", CancellationToken.None);

        var td = project.Documents.Single(d => d.PageId == "td");
        td.Files.Should().ContainSingle().Which.Name.Should().Be("flow.docx");
        Encoding.UTF8.GetString(td.Files[0].Bytes).Should().Be("flow text");
        mcp.Downloaded.Should().Equal("att-docx");
    }

    [Fact]
    public async Task Image_and_oversized_attachments_are_listed_as_skipped_not_downloaded()
    {
        var mcp = new FakeMcpClient();
        mcp.Add("root", "folder", "Root", Space);
        mcp.Add("p", "page", "Page", Space, parent: "root").WithBody("# P")
            .WithAttachment("img", "diagram.png", 500, [1])
            .WithAttachment("big", "huge.pdf", 26L * 1024 * 1024, [1]);

        var project = await new ConfluenceCollector(mcp, Allowed).CollectAsync(Space, "root", CancellationToken.None);

        project.Skipped.Should().Contain(s => s.Path.EndsWith("diagram.png") && s.Reason.Contains("not read"));
        project.Skipped.Should().Contain(s => s.Path.EndsWith("huge.pdf") && s.Reason.Contains("size"));
        mcp.Downloaded.Should().BeEmpty();
    }

    [Fact]
    public async Task Child_in_another_space_is_skipped()
    {
        var mcp = new FakeMcpClient();
        mcp.Add("root", "folder", "Root", Space);
        mcp.Add("foreign", "page", "Foreign", "DEMO", parent: "root").WithBody("x");

        var project = await new ConfluenceCollector(mcp, Allowed).CollectAsync(Space, "root", CancellationToken.None);

        project.Documents.Should().BeEmpty();
        project.Skipped.Should().Contain(s => s.Reason == "outside the root space");
    }

    [Fact]
    public async Task Space_not_on_the_allow_list_is_refused_before_any_read()
    {
        var mcp = Tree();

        var act = () => new ConfluenceCollector(mcp, new HashSet<string>(StringComparer.Ordinal)).CollectAsync(Space, "root", CancellationToken.None);

        await act.Should().ThrowAsync<SourceValidationException>();
        mcp.Downloaded.Should().BeEmpty();
    }

    [Fact]
    public async Task Root_that_is_not_in_the_space_is_refused()
    {
        var act = () => new ConfluenceCollector(Tree(), Allowed).CollectAsync(Space, "missing", CancellationToken.None);

        await act.Should().ThrowAsync<SourceValidationException>();
    }
}
