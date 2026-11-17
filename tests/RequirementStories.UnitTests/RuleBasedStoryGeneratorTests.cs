using FluentAssertions;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.UnitTests;

// FR-GEN-01..04, FR-GEN-07: offline story generation from the document's own statements. It never invents content.
public class RuleBasedStoryGeneratorTests
{
    private static readonly GenerationOptions Options = new("1.0", Granularity.PerRequirementHeading, "rule-based", false);

    private static SourceItem Item(params Section[] sections) => new(
        "login.md", "Login", "local", "brain/requirements/login.md", "hash", "text", sections, 0, DateTimeOffset.UnixEpoch);

    private static Task<GenerationOutcome> Generate(SourceItem item) =>
        new RuleBasedStoryGenerator().GenerateAsync(item, Options, CancellationToken.None);

    [Fact]
    public async Task Heading_with_shall_statement_becomes_a_must_story()
    {
        var outcome = await Generate(Item(new Section("Login", "The system shall allow users to sign in with email.")));

        outcome.Succeeded.Should().BeTrue();
        var story = outcome.StorySet!.Stories.Should().ContainSingle().Subject;
        story.Title.Should().Be("Login");
        story.Priority.Should().Be(Priority.Must);
        story.AcceptanceCriteria.Should().ContainSingle(ac => ac.Contains("allow users to sign in with email"));
    }

    [Fact]
    public async Task Role_is_taken_from_an_as_a_sentence()
    {
        var outcome = await Generate(Item(new Section("Reset",
            "As a registered user, I want to reset my password. The system shall email a reset link.")));

        var story = outcome.StorySet!.Stories.Should().ContainSingle().Subject;
        story.Role.Should().Be("registered user");
        story.OpenQuestions.Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_role_defaults_to_user_and_asks_a_question()
    {
        var outcome = await Generate(Item(new Section("Login", "The system shall allow users to sign in.")));

        var story = outcome.StorySet!.Stories.Single();
        story.Role.Should().Be("user");
        story.OpenQuestions.Should().Contain(q => q.Contains("role"));
    }

    [Fact]
    public async Task Section_without_requirement_statement_is_skipped_and_noted()
    {
        var outcome = await Generate(Item(
            new Section("Background", "This is background information only."),
            new Section("Login", "The system shall allow users to sign in.")));

        outcome.StorySet!.Stories.Should().ContainSingle();
        outcome.StorySet.Summary.Should().Contain("Background");
    }

    [Fact]
    public async Task Document_with_no_requirement_statements_fails_cleanly()
    {
        var outcome = await Generate(Item(new Section("Notes", "Just some notes.")));

        outcome.Succeeded.Should().BeFalse();
        outcome.FailureReason.Should().Contain("no requirement statements");
    }

    [Fact]
    public async Task Should_statement_gives_should_priority()
    {
        var outcome = await Generate(Item(new Section("Export", "The system should export a CSV file.")));

        outcome.StorySet!.Stories.Single().Priority.Should().Be(Priority.Should);
    }

    [Fact]
    public async Task Output_is_identical_on_every_run()
    {
        var item = Item(new Section("Login", "The system shall allow users to sign in."),
            new Section("Reset", "As a user, I want to reset. The system must send a link."));

        var first = await Generate(item);
        var second = await Generate(item);

        second.StorySet!.Stories.Should().BeEquivalentTo(first.StorySet!.Stories);
        second.StorySet.Summary.Should().Be(first.StorySet.Summary);
    }

    [Fact]
    public async Task Every_story_has_acceptance_criteria_taken_from_the_source()
    {
        var outcome = await Generate(Item(new Section("Login", "The system shall allow sign in. The system must lock after 5 failures.")));

        foreach (var story in outcome.StorySet!.Stories)
        {
            story.AcceptanceCriteria.Should().NotBeEmpty();
            story.AcceptanceCriteria.Should().OnlyContain(ac => ac.StartsWith("Given ", StringComparison.Ordinal) && ac.Contains(" then "));
        }
    }
}
