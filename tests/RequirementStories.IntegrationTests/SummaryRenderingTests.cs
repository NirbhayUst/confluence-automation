using FluentAssertions;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Publishing;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-GEN-10, SPEC 7.5, A24: the summary layout, used when a story set carries no stories.
public class SummaryRenderingTests
{
    private static readonly PublicationContext Context = new(
        Area: "auth",
        SourceTitle: "Login",
        SourceType: "confluence",
        SourceId: "page-1",
        SourceLocation: "https://example.invalid/wiki/spaces/DEMO/pages/1",
        SourceHash: "abc123");

    private static StorySet Summary() => new(
        SourceId: "page-1",
        Summary: "Users sign in with email and password.",
        Stories: [],
        Model: "qwen3:8b",
        TemplateVersion: "1.0",
        Granularity: Granularity.PerRequirementHeading,
        KeyPoints: ["Email and password"],
        OpenQuestions: []);

    [Fact]
    public void Summary_layout_has_summary_key_points_and_open_questions_and_no_story_headings()
    {
        var content = new MarkdownRenderer().Render(Summary(), Context).Content;

        content.Should().Contain("## Summary");
        content.Should().Contain("## Key Points");
        content.Should().Contain("- Email and password");
        content.Should().Contain("## Open Questions");
        content.Should().Contain("## Open Questions\n\n- None");
        content.Should().NotContain("## User Stories");
        content.Should().NotContain("### US-");
        content.Should().NotContain("## Traceability");
    }

    // Reviewer finding 10: a title with no ASCII letters or digits must not give an empty file name.
    [Fact]
    public void Slug_falls_back_when_title_has_no_ascii_letters()
    {
        MarkdownRenderer.Slug("日本語").Should().Be("untitled");
    }

    [Fact]
    public void Summary_layout_is_deterministic()
    {
        var first = new MarkdownRenderer().Render(Summary(), Context);
        var second = new MarkdownRenderer().Render(Summary(), Context);

        second.Content.Should().Be(first.Content);
        second.RelativePath.Should().Be(first.RelativePath);
    }
}
