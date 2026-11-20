using System.Text;
using FluentAssertions;
using RequirementStories.Application.Publishing;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-MD-01..04, FR-TRC-01: deterministic rendering in the SPEC 7.2 and 7.4 format.
public class MarkdownRendererTests
{
    private static readonly PublicationContext Context = new(
        Area: "auth",
        SourceTitle: "Login",
        SourceType: "local",
        SourceId: "docs/login.md",
        SourceLocation: "brain/requirements/login.md",
        SourceHash: "abc123");

    private static StorySet Set(string title = "Login") => new(
        SourceId: "docs/login.md",
        Summary: "Users sign in with email and password.",
        Stories:
        [
            new UserStory(
                Id: "US-4e1a4a3b-01",
                Title: "Sign in",
                Role: "registered user",
                Capability: "to sign in with my email and password",
                Benefit: "I can access my account",
                Priority: Priority.Must,
                AcceptanceCriteria: ["Given a registered user, when they submit valid credentials, then they are signed in"],
                Assumptions: [],
                OpenQuestions: [],
                SourceReferences: ["Login"]),
        ],
        Model: "claude-sonnet-5-5",
        TemplateVersion: "1.0",
        Granularity: Granularity.PerRequirementHeading);

    private static string GoldenPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RequirementStories.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tests", "RequirementStories.IntegrationTests", "Golden", "login.expected.md");
    }

    [Fact]
    public void Render_matches_golden_file()
    {
        var file = new MarkdownRenderer().Render(Set(), Context);

        // Ruling (Task 0): core.autocrlf checks the golden file out with CRLF; the renderer emits LF. Compare with
        // line endings normalised so the test is platform-neutral. Renderer output is unchanged (FR-MD-04).
        var expected = File.ReadAllText(GoldenPath(), Encoding.UTF8).Replace("\r\n", "\n");
        file.Content.Replace("\r\n", "\n").Should().Be(expected);
    }

    [Fact]
    public void Render_is_byte_identical_across_runs()
    {
        var renderer = new MarkdownRenderer();

        var first = Encoding.UTF8.GetBytes(renderer.Render(Set(), Context).Content);
        var second = Encoding.UTF8.GetBytes(renderer.Render(Set(), Context).Content);

        second.Should().Equal(first);
    }

    [Fact]
    public void Front_matter_has_no_job_id_or_publish_time()
    {
        var content = new MarkdownRenderer().Render(Set(), Context).Content;

        content.Should().NotContain("job_id");
        content.Should().NotContain("published_at");
    }

    [Fact]
    public void Front_matter_values_are_escaped_for_yaml()
    {
        var context = Context with
        {
            SourceTitle = "Login \"core\"",
            SourceLocation = @"C:\repo\brain\requirements\login.md",
        };

        var content = new MarkdownRenderer().Render(Set(), context).Content;

        content.Should().Contain("title: \"Login \\\"core\\\"\"");
        content.Should().Contain("source_location: \"C:\\\\repo\\\\brain\\\\requirements\\\\login.md\"");
    }

    [Fact]
    public void Path_is_under_userstories_area_with_title_slug_and_short_hash()
    {
        var file = new MarkdownRenderer().Render(Set(title: "Login: Email & Password"), Context with { SourceTitle = "Login: Email & Password" });

        file.RelativePath.Should().Be("userstories/auth/login-email-password--4e1a4a3b.md");
    }
}
