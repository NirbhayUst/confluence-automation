using Microsoft.EntityFrameworkCore;
using RequirementStories.Api.Pipeline;
using RequirementStories.Api.Settings;
using RequirementStories.Application.Collection;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Pipeline;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Infrastructure;
using RequirementStories.Infrastructure.Headless;
using RequirementStories.Parsing;

var builder = WebApplication.CreateBuilder(args);

// Settings come from configuration. Relative paths are anchored at the repository root, not the working folder.
var configured = builder.Configuration.GetSection("App").Get<AppSettings>() ?? new AppSettings();
var settings = configured with
{
    OutputRoot = RepoRoot.Resolve(configured.OutputRoot),
    PromptsFolder = RepoRoot.Resolve(configured.PromptsFolder),
};
builder.Services.AddSingleton(settings);

builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite($"Data Source={settings.DatabasePath}"));
builder.Services.AddScoped<IJobStore, EfJobStore>();

builder.Services.AddSingleton<IDocumentReader, DocumentParserRegistry>();
builder.Services.AddSingleton<ISensitiveDataScanner, RegexSensitiveDataScanner>();

// Grok (the consolidation LLM). The key is read from the variable named in settings, and sent only over https.
builder.Services.AddSingleton<ILlmClient>(_ => new GroqLlmClient(
    CreateLlmHttp(settings.LlmBaseUrl),
    EnvironmentSecrets.Get(settings.LlmApiKeyVariable) ?? string.Empty));

// The Superpower and SpecKit runs: Claude Code in print mode, on the login of this machine. Each run uses its own empty
// working folder, so the repository's CLAUDE.md and project settings are not loaded into it.
builder.Services.AddSingleton<IHeadlessAgent>(_ => new ClaudeCodeAgent(
    settings.ClaudeCodePath,
    TimeSpan.FromMinutes(settings.ClaudeCodeTimeoutMinutes),
    settings.ClaudeCodeModel,
    settings.ClaudeCodeEffort));

// Confluence through mcp-atlassian. With no command configured, every call fails with a clear message.
builder.Services.AddSingleton<IMcpClient>(_ => settings.ConfluenceCommand.Length == 0
    ? new NotConfiguredMcpClient()
    : new ConfluenceMcpClient(new StdioMcpClient(
        () => new ProcessMcpTransport(settings.ConfluenceCommand, settings.ConfluenceArgs),
        TimeSpan.FromSeconds(60))));
builder.Services.AddSingleton<IConfluenceCollector>(sp => new ConfluenceCollector(
    sp.GetRequiredService<IMcpClient>(),
    new HashSet<string>(settings.ConfluenceSpaces, StringComparer.Ordinal)));

builder.Services.AddSingleton<IPromptLibrary>(_ => new FilePromptLibrary(settings.PromptsFolder));
builder.Services.AddSingleton<IOutputWriter>(_ => new FileOutputWriter(settings.OutputRoot));

builder.Services.AddScoped(sp => new PipelineRunner(
    sp.GetRequiredService<IConfluenceCollector>(),
    sp.GetRequiredService<ISensitiveDataScanner>(),
    sp.GetRequiredService<IDocumentReader>(),
    sp.GetRequiredService<ILlmClient>(),
    sp.GetRequiredService<IHeadlessAgent>(),
    sp.GetRequiredService<IPromptLibrary>(),
    sp.GetRequiredService<IOutputWriter>(),
    sp.GetRequiredService<IJobStore>(),
    new PipelineOptions(settings.Area, settings.LlmModel, settings.TokenBudgetChars, settings.LlmMaxParallelBatches),
    sp.GetRequiredService<ILogger<PipelineRunner>>()));
builder.Services.AddSingleton<PipelineJobs>();

var app = builder.Build();

app.UseExceptionHandler();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.MapControllers();

// Create the database, and mark jobs that a previous shutdown left in flight as failed.
using (var scope = app.Services.CreateScope())
{
    DatabaseSchema.Ensure(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await scope.ServiceProvider.GetRequiredService<PipelineRunner>().RecoverInterruptedAsync(CancellationToken.None);
}

app.Run();

// The key travels in every request, so the LLM endpoint must be https.
static HttpClient CreateLlmHttp(string baseUrl)
{
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("App:LlmBaseUrl must be an absolute https URL");
    return new HttpClient
    {
        BaseAddress = new Uri(uri.AbsoluteUri.TrimEnd('/') + "/"),
        // A consolidation call can run longer than two minutes when the model reasons at length. A shorter timeout turns
        // a slow reply into a failed job.
        Timeout = TimeSpan.FromMinutes(5),
    };
}

// Exposed for integration tests (WebApplicationFactory<Program>).
public partial class Program;
