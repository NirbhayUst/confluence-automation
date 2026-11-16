using FluentAssertions;
using Microsoft.Extensions.Configuration;
using RequirementStories.Api.Settings;
using RequirementStories.Domain;

namespace RequirementStories.IntegrationTests;

// FR-CFG-01, FR-CFG-02: defaults follow the spec; configuration holds no secrets.
public class AppSettingsTests
{
    private static string ApiFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RequirementStories.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "RequirementStories.Api");
    }

    [Fact]
    public void Defaults_follow_spec()
    {
        var s = new AppSettings();
        s.TokenBudgetChars.Should().Be(60000);
        s.GitHubBranch.Should().Be("main");
        s.OutputRoot.Should().Be("brain");
        s.Destination.Should().Be(Destination.Local);
        s.AllowedRoots.Should().Equal("brain/requirements");
    }

    [Fact]
    public void Configuration_binds_app_section()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(ApiFolder(), "appsettings.json"))
            .Build();
        var s = config.GetSection("App").Get<AppSettings>();
        s.Should().NotBeNull();
        s!.Destination.Should().Be(Destination.Local);
        s.TokenBudgetChars.Should().Be(60000);
    }

    [Fact]
    public void Appsettings_contain_no_secret_keys()
    {
        var text = File.ReadAllText(Path.Combine(ApiFolder(), "appsettings.json"));
        foreach (var word in new[] { "apikey", "api_key", "githubtoken", "anthropic", "secret", "password" })
            text.ToLowerInvariant().Should().NotContain(word, "secrets must come from environment variables (FR-CFG-02)");
    }
}
