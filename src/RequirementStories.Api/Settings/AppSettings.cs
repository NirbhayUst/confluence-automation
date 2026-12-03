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

    // FR-GEN-08, A3 (owner, 2026-11-20): the LLM endpoint and model. Default is Groq; the key is GROQ_API_KEY.
    // The base URL must be https, because the key is sent with every request. The chat path is "chat/completions".
    public string LlmBaseUrl { get; init; } = "https://api.groq.com/openai/v1";
    public string LlmModel { get; init; } = "openai/gpt-oss-120b";

    // "Generate from all three": the Claude Code executable used for the headless runs. Uses the login on this machine.
    // Set this to the full path if "claude" is not on PATH.
    public string ClaudeCodePath { get; init; } = "claude";

    // FR-SRC-05, FR-SRC-08, FR-SRC-09: the MCP server command and arguments. The token is never here;
    // the server reads CONFLUENCE_API_TOKEN from the environment (FR-CFG-02).
    public string ConfluenceCommand { get; init; } = string.Empty;

    // FR-SRC-10: the Confluence site host, for example "your-site.atlassian.net". A page URL on any other host is rejected.
    public string ConfluenceHost { get; init; } = string.Empty;
    public IReadOnlyList<string> ConfluenceArgs { get; init; } = ["--read-only"];

    // FR-SRC-07, A19: the allow-list of Confluence space keys. The owner sets these in user configuration.
    public IReadOnlyList<string> ConfluenceSpaces { get; init; } = [];

    // FR-AUT-01: schedules are off by default and live in configuration in v0.9.
    public bool SchedulesEnabled { get; init; } = false;
    public IReadOnlyList<ScheduleSettings> Schedules { get; init; } = [];
}

// FR-AUT-01: one scheduled run per space.
public sealed record ScheduleSettings(string Name, string Space, int IntervalHours, string Destination);

// FR-CFG-02: secrets come only from environment variables, never from configuration files.
public static class EnvironmentSecrets
{
    public static string? AnthropicApiKey => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
    public static string? GitHubToken => Environment.GetEnvironmentVariable("GITHUB_TOKEN");
    public static string? GroqApiKey => Environment.GetEnvironmentVariable("GROQ_API_KEY");
}
