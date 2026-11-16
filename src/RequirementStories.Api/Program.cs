using RequirementStories.Api.Settings;

var builder = WebApplication.CreateBuilder(args);

// FR-CFG-01: settings are bound from configuration; secrets are never in appsettings (FR-CFG-02).
builder.Services.AddSingleton(_ => builder.Configuration.GetSection("App").Get<AppSettings>() ?? new AppSettings());

var app = builder.Build();

// NFR-08: health endpoint is the only unversioned endpoint (SPEC 8.7).
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

app.Run();

// Exposed for integration tests (WebApplicationFactory<Program>).
public partial class Program;
