using FluentAssertions;
using RequirementStories.Api.Summaries;

namespace RequirementStories.IntegrationTests;

// FR-SRC-10: the summary written for a page is found by its source_id, so it can be shown after Summarise.
public class SummaryFileFinderTests
{
    private static string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rs-finder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Doc(string sourceId, string title, string body) => $"""
        ---
        id: REQ-1
        title: "{title}"
        source_type: confluence
        source_id: "{sourceId}"
        source_location: "https://example.invalid/wiki/spaces/DEMO/pages/{sourceId}"
        generated_by: "openai/gpt-oss-120b"
        status: published
        ---

        # {title}

        {body}
        """;

    [Fact]
    public void Returns_the_body_and_metadata_of_the_file_that_names_the_page()
    {
        var folder = Folder();
        File.WriteAllText(Path.Combine(folder, "login--aaaa.md"), Doc("42", "Login", "## Summary\n\nUsers sign in."));
        File.WriteAllText(Path.Combine(folder, "other--bbbb.md"), Doc("7", "Other", "Not this one."));

        var found = SummaryFileFinder.Find(folder, "42");

        found.Should().NotBeNull();
        found!.Title.Should().Be("Login");
        found.GeneratedBy.Should().Be("openai/gpt-oss-120b");
        found.SourceLocation.Should().Be("https://example.invalid/wiki/spaces/DEMO/pages/42");
        found.Markdown.Should().StartWith("# Login").And.Contain("Users sign in.").And.NotContain("source_id");
    }

    [Fact]
    public void Newest_file_wins_when_the_title_changed_and_two_files_name_the_page()
    {
        var folder = Folder();
        var older = Path.Combine(folder, "old--aaaa.md");
        var newer = Path.Combine(folder, "new--bbbb.md");
        File.WriteAllText(older, Doc("42", "Old title", "Old body."));
        File.WriteAllText(newer, Doc("42", "New title", "New body."));
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-1));
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow);

        SummaryFileFinder.Find(folder, "42")!.Markdown.Should().Contain("New body.");
    }

    [Fact]
    public void Returns_null_when_no_file_names_the_page_or_the_folder_is_missing()
    {
        var folder = Folder();
        File.WriteAllText(Path.Combine(folder, "other--bbbb.md"), Doc("7", "Other", "Body."));

        SummaryFileFinder.Find(folder, "42").Should().BeNull();
        SummaryFileFinder.Find(Path.Combine(folder, "missing"), "42").Should().BeNull();
    }

    [Fact]
    public void Ignores_files_without_front_matter()
    {
        var folder = Folder();
        File.WriteAllText(Path.Combine(folder, "plain.md"), "source_id: \"42\"\nno front matter here");

        SummaryFileFinder.Find(folder, "42").Should().BeNull();
    }
}
