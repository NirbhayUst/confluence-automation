namespace RequirementStories.Api.Settings;

// Settings come from configuration. Secrets never do: they are read from environment variables by name.
public sealed record AppSettings
{
    // Where outputs go, relative to the repository root: brain/userstories/<area>/<project>/.
    public string OutputRoot { get; init; } = "brain";
    public string Area { get; init; } = "general";

    // The prompt files (constitution.md, setup.md, ...), relative to the repository root.
    public string PromptsFolder { get; init; } = "prompts";

    // Characters of source text sent to Grok in one request. A larger root folder is split into batches.
    // Groq's limit on this model is 8,000 tokens per minute, counting input and the output cap together. Dense Confluence
    // text uses about three characters per token, so a 5,000-character budget plus the prompt files stays near 3,000
    // input tokens. The output cap is 3,000 (GroqLlmClient). Larger budgets returned 413 for real documents.
    public int TokenBudgetChars { get; init; } = 8000;

    // Grok (the consolidation step). The default is Groq's OpenAI-compatible endpoint. The base URL must be https,
    // because the key is sent with every request. To use another OpenAI-compatible provider, change the three values
    // below (base URL, model, key variable); no code change is needed.
    public string LlmBaseUrl { get; init; } = "https://api.groq.com/openai/v1";
    public string LlmModel { get; init; } = "openai/gpt-oss-120b";
    public string LlmApiKeyVariable { get; init; } = "GROQ_API_KEY";

    // How many Grok batch calls may run at once. Calls are paced to the tokens-per-minute allowance Groq reports, so any
    // value is safe: extra calls wait for room instead of failing. It only shortens the run when the allowance fits more
    // than one batch a minute. On 8,000 tokens per minute one batch (about 6,600 tokens) nearly fills it, so 1 is enough.
    public int LlmMaxParallelBatches { get; init; } = 1;

    // The Claude Code executable used for the Superpower and SpecKit runs. Set the full path if "claude" is not on PATH.
    public string ClaudeCodePath { get; init; } = "claude";

    // The model for the spec runs (passed as --model). Empty uses the login's default model. The spec is long, and most
    // of each run is spent writing it, so a faster model shortens the run.
    public string ClaudeCodeModel { get; init; } = "sonnet";

    // The effort level for the spec runs (passed as --effort, e.g. low, medium, high). Empty uses the default.
    public string ClaudeCodeEffort { get; init; } = string.Empty;

    // How long one spec run may take before it is stopped and recorded as failed.
    public int ClaudeCodeTimeoutMinutes { get; init; } = 15;

    // The Confluence MCP server (mcp-atlassian) and its arguments. CONFLUENCE_URL, CONFLUENCE_USERNAME and
    // CONFLUENCE_API_TOKEN are read by that server from the environment, not from here.
    public string ConfluenceCommand { get; init; } = string.Empty;
    public IReadOnlyList<string> ConfluenceArgs { get; init; } = ["--read-only"];

    // The site host, for example "your-site.atlassian.net". A root URL on any other host is rejected.
    public string ConfluenceHost { get; init; } = string.Empty;

    // The allow-list of space keys. Pages and folders outside these spaces are never read.
    public IReadOnlyList<string> ConfluenceSpaces { get; init; } = [];

    // The SQLite file that holds jobs.
    public string DatabasePath { get; init; } = "requirement-stories.db";
}

public static class EnvironmentSecrets
{
    public static string? Get(string variableName) => Environment.GetEnvironmentVariable(variableName);
}
