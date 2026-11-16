using RequirementStories.Domain;

namespace RequirementStories.Api.Settings;

// FR-CFG-01: settings managed from configuration. Defaults follow SPEC 7.3, 5.4 and 5.2.
public sealed record AppSettings
{
    // FR-SRC-01, A16: the only roots the application may read from in v1.
    public IReadOnlyList<string> AllowedRoots { get; init; } = ["brain/requirements"];

    // FR-OUT-01: the local output folder; the default is the brain/ folder at the repo root.
    public string OutputRoot { get; init; } = "brain";

    // A1: area names come from this setting, never from the source path.
    public string Area { get; init; } = "general";

    // Anthropic model ID; configurable (FR-GEN-01).
    public string Model { get; init; } = "claude-sonnet-5-5";

    // FR-PRS-03: chunk budget in characters.
    public int TokenBudgetChars { get; init; } = 60000;

    // FR-OUT-02: default destination is local.
    public Destination Destination { get; init; } = Destination.Local;

    // FR-GH-01: repository and base branch used for publication. The owner sets the repository.
    public string GitHubRepo { get; init; } = string.Empty;
    public string GitHubBranch { get; init; } = "main";

    // NFR-04: the SQLite file that holds jobs.
    public string DatabasePath { get; init; } = "requirement-stories.db";
}

// FR-CFG-02: secrets come only from environment variables, never from configuration files.
public static class EnvironmentSecrets
{
    public static string? AnthropicApiKey => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
    public static string? GitHubToken => Environment.GetEnvironmentVariable("GITHUB_TOKEN");
}
