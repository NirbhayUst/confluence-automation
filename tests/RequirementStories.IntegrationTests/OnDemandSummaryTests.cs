using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RequirementStories.Application.Generation;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-SRC-10: POST /api/v1/summaries summarises one page given by its full URL. FR-SRC-07: the allow-list is checked first.
public class OnDemandSummaryTests
{
    private const string Summary = """{"summary":"Users sign in.","keyPoints":["Sign in"],"openQuestions":[]}""";

    [Fact]
    public async Task Rejects_space_not_on_allow_list_with_zero_mcp_calls()
    {
        var mcp = new CountingMcp();
        using var factory = Build(mcp, Output(), new FixedLlm(Summary));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/summaries",
            new { pageUrl = "https://example.invalid/wiki/spaces/OTHER/pages/1" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        mcp.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Rejects_bare_page_id()
    {
        using var factory = Build(new CountingMcp(), Output(), new FixedLlm(Summary));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/summaries", new { pageUrl = "1" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // Reviewer finding 7: the URL names an allowed space, but the page itself lives elsewhere. Its body must not be read.
    [Fact]
    public async Task Rejects_page_whose_real_space_is_not_allowed_before_its_body_is_read()
    {
        var mcp = new CountingMcp { PageInAllowedSpace = false };
        using var factory = Build(mcp, Output(), new FixedLlm(Summary));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/summaries",
            new { pageUrl = "https://example.invalid/wiki/spaces/DEMO/pages/1" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        mcp.GetPageCalls.Should().Be(0);
    }

    [Fact]
    public async Task Post_summaries_writes_one_summary_file_and_returns_ok_for_allowed_page()
    {
        var output = Output();
        using var factory = Build(new CountingMcp(), output, new FixedLlm(Summary));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/summaries",
            new { pageUrl = "https://example.invalid/wiki/spaces/DEMO/pages/1/Login" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var files = Directory.GetFiles(output, "*.md", SearchOption.AllDirectories);
        files.Should().ContainSingle();
        (await File.ReadAllTextAsync(files[0], TestContext.Current.CancellationToken)).Should().Contain("## Key Points");
    }

    // Reviewer finding 9: a job that did not publish must not answer as if the work is pending.
    [Fact]
    public async Task Failed_summary_returns_422_with_the_job_status()
    {
        using var factory = Build(new CountingMcp(), Output(), new FailingLlm());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/summaries",
            new { pageUrl = "https://example.invalid/wiki/spaces/DEMO/pages/1" }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("Failed");
    }

    private static string Output() => Path.Combine(Path.GetTempPath(), "rs-ondemand-" + Guid.NewGuid().ToString("N"));

    private static WebApplicationFactory<Program> Build(CountingMcp mcp, string outputRoot, ILlmClient llm)
    {
        var root = Path.Combine(outputRoot, "..", "db-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("App:ConfluenceHost", "example.invalid");
            builder.UseSetting("App:ConfluenceSpaces:0", "DEMO");
            builder.UseSetting("App:OutputRoot", outputRoot);
            builder.UseSetting("App:DatabasePath", Path.Combine(root, "jobs.db"));
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IMcpClient>(mcp);
                services.AddSingleton<ILlmClient>(llm);
            });
        });
    }

    // Counts every call. Pages are served from DEMO; PageInAllowedSpace simulates a page that lives elsewhere.
    private sealed class CountingMcp : IMcpClient
    {
        public int Calls { get; private set; }
        public int GetPageCalls { get; private set; }
        public bool PageInAllowedSpace { get; init; } = true;

        public Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<McpPageSummary>>([]);
        }

        public Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(PageInAllowedSpace);
        }

        public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct)
        {
            Calls++;
            GetPageCalls++;
            return Task.FromResult(new McpPage(pageId, "DEMO", "Login",
                "https://example.invalid/wiki/spaces/DEMO/pages/" + pageId, "<p>Users sign in.</p>", DateTimeOffset.UnixEpoch));
        }
    }

    private sealed class FixedLlm(string reply) : ILlmClient
    {
        public Task<string> CompleteAsync(string prompt, string model, CancellationToken ct) => Task.FromResult(reply);
    }

    private sealed class FailingLlm : ILlmClient
    {
        public Task<string> CompleteAsync(string prompt, string model, CancellationToken ct) =>
            throw new HttpRequestException("connection refused");
    }
}
