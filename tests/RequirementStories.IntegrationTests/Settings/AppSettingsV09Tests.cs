using System.Reflection;
using FluentAssertions;
using RequirementStories.Api.Settings;

namespace RequirementStories.IntegrationTests.Settings;

// FR-CFG-01, FR-CFG-02: v0.9 settings defaults and the rule that no secret is a settings property.
// Ruling (Task 1): placed here, not in UnitTests, because AppSettings lives in the Api project and the
// UnitTests project may not reference Api (ProjectReferenceRulesTests).
public class AppSettingsV09Tests
{
    [Fact]
    public void Defaults_keep_schedules_off()
    {
        var settings = new AppSettings();

        settings.SchedulesEnabled.Should().BeFalse();
        settings.Schedules.Should().BeEmpty();
        settings.LlmModel.Should().Be("openai/gpt-oss-120b");
        settings.LlmBaseUrl.Should().Be("https://api.groq.com/openai/v1");
        settings.ConfluenceSpaces.Should().BeEmpty();
        settings.ConfluenceArgs.Should().BeEquivalentTo(new[] { "--read-only" });
    }

    [Fact]
    public void No_secret_property_on_settings()
    {
        var names = typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name);

        // Ruling (Task 1, as in phase 1): match the specific secret names, not a bare "Token". TokenBudgetChars is a
        // legitimate chunk budget (FR-PRS-03). Cost if wrong: a secret with an unlisted name could slip through.
        names.Should().NotContain(n => n.EndsWith("ApiToken") || n.EndsWith("AccessToken") || n.EndsWith("GitHubToken")
            || n.EndsWith("ApiKey") || n.Contains("Secret") || n.Contains("Password"));
    }
}
