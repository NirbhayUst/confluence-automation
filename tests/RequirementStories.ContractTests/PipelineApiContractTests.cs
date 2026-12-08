using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RequirementStories.ContractTests;

// The one v1 endpoint: POST /api/v1/pipeline starts a job, GET /api/v1/pipeline/{id} reads it.
// The Confluence server is not configured here, so a started job fails at its first step, without any network call.
public class PipelineApiContractTests : IClassFixture<PipelineApiContractTests.PipelineFactory>
{
    private readonly PipelineFactory _factory;

    public PipelineApiContractTests(PipelineFactory factory) => _factory = factory;

    public sealed class PipelineFactory : WebApplicationFactory<Program>
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "rs-contract-" + Guid.NewGuid().ToString("N"));

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            Directory.CreateDirectory(_dir);
            builder.UseSetting("App:ConfluenceHost", "ust-team-sdd.atlassian.net");
            builder.UseSetting("App:ConfluenceSpaces:0", "~ABC");
            builder.UseSetting("App:OutputRoot", Path.Combine(_dir, "brain"));
            builder.UseSetting("App:DatabasePath", Path.Combine(_dir, "jobs.db"));
        }
    }

    private const string GoodUrl = "https://ust-team-sdd.atlassian.net/wiki/spaces/~ABC/folder/2064385/CashPayment";

    [Fact]
    public async Task Missing_folder_url_is_a_400_problem()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/pipeline", new { folderUrl = "" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Url_on_another_host_is_a_400_and_names_no_host()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/pipeline", new { folderUrl = "https://evil.example.com/wiki/spaces/~ABC/folder/1" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("evil.example.com");
    }

    [Fact]
    public async Task Space_outside_the_allow_list_is_a_400()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/pipeline",
            new { folderUrl = "https://ust-team-sdd.atlassian.net/wiki/spaces/DEMO/folder/1" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("allow-list");
    }

    [Fact]
    public async Task Valid_root_is_accepted_with_a_job_id_that_can_be_read_back()
    {
        using var client = _factory.CreateClient();

        var accepted = await client.PostAsJsonAsync("/api/v1/pipeline", new { folderUrl = GoodUrl });

        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var body = await accepted.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        body.Should().ContainKey("id");
        accepted.Headers.Location!.ToString().Should().Be($"/api/v1/pipeline/{body!["id"]}");

        var job = await client.GetAsync($"/api/v1/pipeline/{body["id"]}");

        job.StatusCode.Should().Be(HttpStatusCode.OK);
        (await job.Content.ReadAsStringAsync()).Should().Contain(body["id"]);
    }

    [Fact]
    public async Task Unknown_job_id_is_a_404_problem()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/pipeline/does-not-exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
