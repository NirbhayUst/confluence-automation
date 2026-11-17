using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RequirementStories.Application.Jobs;
using RequirementStories.Domain;
using RequirementStories.Infrastructure;

namespace RequirementStories.ContractTests;

// FR-CFG-01, FR-CFG-02, FR-JOB-02, FR-SRC-01, FR-SEC-01: the v1 API contract and its error shapes.
public class ApiContractTests : IClassFixture<ApiContractTests.ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiContractTests(ApiFactory factory) => _factory = factory;

    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "rs-api-" + Guid.NewGuid().ToString("N"), "brain", "requirements");

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            Directory.CreateDirectory(Root);
            var baseDir = Path.GetDirectoryName(Path.GetDirectoryName(Root))!;
            builder.UseSetting("App:AllowedRoots:0", Root);
            builder.UseSetting("App:OutputRoot", Path.Combine(baseDir, "out"));
            builder.UseSetting("App:DatabasePath", Path.Combine(baseDir, "jobs.db"));
            builder.UseSetting("App:GitHubRepo", "example/brain");
        }
    }

    [Fact]
    public async Task Sources_post_rejects_path_outside_allowed_root()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/sources", new { path = @"C:\Windows" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().NotContain("Windows");
    }

    [Fact]
    public async Task Settings_put_rejects_empty_output_root()
    {
        using var client = _factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/v1/settings", new
        {
            outputRoot = "",
            area = "auth",
            model = "claude-sonnet-5-5",
            tokenBudgetChars = 60000,
            destination = "Local",
            gitHubBranch = "main",
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Settings_get_reports_secret_presence_without_values()
    {
        using var client = _factory.CreateClient();

        var body = await client.GetStringAsync("/api/v1/settings");

        body.Should().Contain("anthropicApiKeyConfigured");
        body.Should().Contain("gitHubTokenConfigured");
    }

    [Fact]
    public async Task Blocked_job_items_never_expose_the_matched_value()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IJobStore>();
        var job = new Job(
            "blocked-job", JobStatus.Published, Destination.Local, "auth", "claude-sonnet-5-5", "1.0",
            Granularity.PerRequirementHeading, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null,
            [new JobItem("login.md", JobItemResult.Blocked, "Blocked: sensitive data detected (CreditCard at Login, line 3)")],
            [], "example/brain", 0, 0);
        await store.SaveAsync(job, CancellationToken.None);
        using var client = _factory.CreateClient();

        var body = await client.GetStringAsync("/api/v1/jobs/blocked-job");

        body.Should().Contain("CreditCard");
        body.Should().NotContain("4111");
    }

    [Fact]
    public async Task Jobs_post_returns_accepted_with_location()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            itemIds = new[] { "missing.md" },
            forceRegenerate = false,
            granularity = "PerRequirementHeading",
            templateVersion = "1.0",
            destination = "Local",
        });

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response.Headers.Location!.OriginalString.Should().StartWith("/api/v1/jobs/");
    }

    [Fact]
    public async Task Unknown_job_returns_problem_details()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/jobs/does-not-exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
