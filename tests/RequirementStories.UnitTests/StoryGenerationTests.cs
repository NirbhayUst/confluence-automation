using FluentAssertions;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;
using RequirementStories.UnitTests.Fakes;

namespace RequirementStories.UnitTests;

// FR-GEN-01..07, A7, A14: generation is schema-checked, retried once, and cached per input and settings.
public class StoryGenerationTests
{
    private const string ValidJson = """
        {
          "summary": "Users sign in with email and password.",
          "stories": [
            {
              "title": "Sign in",
              "role": "registered user",
              "capability": "sign in with my email and password",
              "benefit": "I can access my account",
              "priority": "Must",
              "acceptanceCriteria": ["Given a registered user, when they submit valid credentials, then they are signed in"],
              "assumptions": [],
              "openQuestions": [],
              "sourceReferences": ["Login"]
            }
          ]
        }
        """;

    private static readonly SourceItem Item = new(
        "docs/login.md", "Login", "local", "brain/requirements/login.md", "abc123",
        "Login\nUsers sign in.", [new Section("Login", "Users sign in.")], 0, DateTimeOffset.UnixEpoch);

    private static GenerationOptions Options(string model = "claude-sonnet-5-5", Granularity granularity = Granularity.PerRequirementHeading) =>
        new(TemplateVersion: "1.0", Granularity: granularity, Model: model, ForceRegenerate: false);

    [Fact]
    public async Task Invalid_json_twice_marks_item_failed()
    {
        var llm = new FakeLlmClient("not json", "still not json");
        var generator = new StoryGenerator(llm, new InMemoryStorySetCache());

        var outcome = await generator.GenerateAsync(Item, Options(), CancellationToken.None);

        outcome.Succeeded.Should().BeFalse();
        outcome.FailureReason.Should().NotBeNullOrWhiteSpace();
        llm.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task Retry_appends_validation_errors_and_succeeds()
    {
        var llm = new FakeLlmClient("not json", ValidJson);
        var generator = new StoryGenerator(llm, new InMemoryStorySetCache());

        var outcome = await generator.GenerateAsync(Item, Options(), CancellationToken.None);

        outcome.Succeeded.Should().BeTrue();
        llm.CallCount.Should().Be(2);
        llm.Prompts[1].Should().Contain("validation");
    }

    [Fact]
    public void Cache_key_changes_with_model_and_granularity()
    {
        var baseKey = StoryCacheKey.From(Item, Options());

        StoryCacheKey.From(Item, Options(model: "claude-opus-5-5")).Should().NotBe(baseKey);
        StoryCacheKey.From(Item, Options(granularity: Granularity.PerFeature)).Should().NotBe(baseKey);
    }

    [Fact]
    public void Story_without_acceptance_criteria_is_rejected()
    {
        var json = ValidJson.Replace("\"acceptanceCriteria\": [\"Given a registered user, when they submit valid credentials, then they are signed in\"]", "\"acceptanceCriteria\": []");

        StorySchema.Validate(json).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Same_input_returns_cached_set_without_llm_call()
    {
        var llm = new FakeLlmClient(ValidJson);
        var generator = new StoryGenerator(llm, new InMemoryStorySetCache());

        var first = await generator.GenerateAsync(Item, Options(), CancellationToken.None);
        var second = await generator.GenerateAsync(Item, Options(), CancellationToken.None);

        llm.CallCount.Should().Be(1);
        second.Succeeded.Should().BeTrue();
        second.StorySet!.Stories.Should().BeEquivalentTo(first.StorySet!.Stories);
    }

    [Fact]
    public async Task Force_regenerate_bypasses_the_cache()
    {
        var llm = new FakeLlmClient(ValidJson, ValidJson);
        var generator = new StoryGenerator(llm, new InMemoryStorySetCache());
        await generator.GenerateAsync(Item, Options(), CancellationToken.None);

        var forced = Options() with { ForceRegenerate = true };
        await generator.GenerateAsync(Item, forced, CancellationToken.None);

        llm.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task Prompt_states_the_no_invention_rule()
    {
        var llm = new FakeLlmClient(ValidJson);
        var generator = new StoryGenerator(llm, new InMemoryStorySetCache());

        await generator.GenerateAsync(Item, Options(), CancellationToken.None);

        llm.Prompts[0].Should().Contain("OpenQuestions").And.Contain("do not invent");
    }
}
