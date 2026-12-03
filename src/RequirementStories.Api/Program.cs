using RequirementStories.Api.Settings;
using Microsoft.EntityFrameworkCore;
using RequirementStories.Api.Jobs;

using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Infrastructure;
using RequirementStories.Parsing;

var builder = WebApplication.CreateBuilder(args);

// FR-CFG-01: settings come from configuration. FR-CFG-02: secrets come only from environment variables.
var configured = builder.Configuration.GetSection("App").Get<AppSettings>() ?? new AppSettings();
// SPEC 7.1: relative paths are anchored at the repository root, not the process's working folder.
var settings = configured with
{
    AllowedRoots = configured.AllowedRoots.Select(RepoRoot.Resolve).ToList(),
    OutputRoot = RepoRoot.Resolve(configured.OutputRoot),
};
builder.Services.AddSingleton(new RuntimeSettings(settings));

builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

// NFR-06: CORS is restricted to the Angular origin.
builder.Services.AddCors(o => o.AddPolicy("angular", p => p
    .WithOrigins("http://localhost:4200")
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite($"Data Source={settings.DatabasePath}"));

var allowedRoots = settings.AllowedRoots.Select(Path.GetFullPath).ToList();
builder.Services.AddSingleton(new AllowedRootPolicy(allowedRoots));
builder.Services.AddSingleton<IDocumentReader, DocumentParserRegistry>();
builder.Services.AddSingleton<ISensitiveDataScanner, RegexSensitiveDataScanner>();
builder.Services.AddSingleton<IStorySetCache, InMemoryStorySetCache>();
// FR-GEN-08, A3 (owner, 2026-11-20): Groq is the only LLM client wired. Page text leaves the company network (A20).
// AnthropicLlmClient stays in the code, unregistered.
builder.Services.AddSingleton<ILlmClient>(_ => new GroqLlmClient(
    CreateLlmHttp(settings.LlmBaseUrl),
    EnvironmentSecrets.GroqApiKey ?? string.Empty));
// FR-GEN-01, FR-GEN-10, A24: the summary generator is the only story generator wired. RuleBasedStoryGenerator and
// StoryGenerator stay in the code, unchanged and unregistered (FR-GEN-09).
builder.Services.AddSingleton<IStoryGenerator, SummaryGenerator>();
builder.Services.AddSingleton<IMarkdownRenderer, MarkdownRenderer>();
builder.Services.AddSingleton<IOutputWriter, LocalOutputWriter>();
builder.Services.AddSingleton<IGitHubClient>(_ => new GitHubRestClient(
    CreateGitHubHttp(),
    settings.GitHubRepo));
builder.Services.AddSingleton<IBrainPublisher, BrainPublisher>();
builder.Services.AddSingleton<IRequirementSource>(sp => new LocalFolderSource(
    sp.GetRequiredService<AllowedRootPolicy>(),
    sp.GetRequiredService<IDocumentReader>(),
    allowedRoots[0]));
builder.Services.AddScoped<IJobStore, EfJobStore>();
builder.Services.AddScoped(sp => new JobRunner(
    sp.GetRequiredService<IRequirementSource>(),
    sp.GetRequiredService<ISensitiveDataScanner>(),
    sp.GetRequiredService<IStoryGenerator>(),
    sp.GetRequiredService<IMarkdownRenderer>(),
    sp.GetRequiredService<IBrainPublisher>(),
    sp.GetRequiredService<IOutputWriter>(),
    sp.GetRequiredService<IJobStore>(),
    Path.GetFullPath(settings.OutputRoot)));
builder.Services.AddSingleton<JobService>();
// "Generate from all three": in-memory status of each click.
builder.Services.AddSingleton<RequirementStories.Api.RequirementDocs.RequirementDocRunStore>();

// FR-SRC-05, FR-SRC-08: the Confluence MCP client. The server process starts on first use, so nothing runs while
// schedules are off. With no command configured, every call fails with a clear message (NotConfiguredMcpClient).
builder.Services.AddSingleton<IMcpClient>(_ => settings.ConfluenceCommand.Length == 0
    ? new NotConfiguredMcpClient()
    : new ConfluenceMcpClient(new StdioMcpClient(
        () => new ProcessMcpTransport(settings.ConfluenceCommand, settings.ConfluenceArgs),
        TimeSpan.FromSeconds(60))));
builder.Services.AddScoped<IPublishedHashStore, EfPublishedHashStore>();
builder.Services.AddScoped<JobRunnerFactory>();
builder.Services.AddSingleton<ScheduledRunner>();
builder.Services.AddHostedService<ScheduledRunService>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseCors("angular");

// NFR-08: the only unversioned endpoint.
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
app.MapControllers();

// NFR-04: create the database and mark jobs interrupted by a previous shutdown as failed.
using (var scope = app.Services.CreateScope())
{
    DatabaseSchema.Ensure(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await scope.ServiceProvider.GetRequiredService<JobRunner>().RecoverInterruptedAsync(CancellationToken.None);
}

app.Run();

// FR-GEN-08, FR-SEC-03: the key travels in every request, so the LLM endpoint must be https.
static HttpClient CreateLlmHttp(string baseUrl)
{
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("App:LlmBaseUrl must be an absolute https URL");
    return new HttpClient
    {
        BaseAddress = new Uri(uri.AbsoluteUri.TrimEnd('/') + "/"),
        Timeout = TimeSpan.FromMinutes(2),
    };
}

static HttpClient CreateGitHubHttp()
{
    var http = new HttpClient { BaseAddress = new Uri("https://api.github.com") };
    var token = EnvironmentSecrets.GitHubToken;
    if (!string.IsNullOrEmpty(token))
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
    http.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
    http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    http.DefaultRequestHeaders.UserAgent.ParseAdd("requirement-stories");
    return http;
}

// Exposed for integration tests (WebApplicationFactory<Program>).
public partial class Program;
