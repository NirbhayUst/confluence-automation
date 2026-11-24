using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-SRC-07, FR-SRC-10: the Documents screen lists pages of the allowed spaces, each with the URL the summary endpoint takes.
public class ConfluencePagesApiTests
{
    [Fact]
    public async Task Spaces_returns_the_configured_host_and_allowed_spaces()
    {
        using var factory = Build(new CountingMcp());
        using var client = factory.CreateClient();

        var body = JsonNode.Parse(await client.GetStringAsync("/api/v1/confluence/spaces", TestContext.Current.CancellationToken))!.AsObject();

        body["host"]!.GetValue<string>().Should().Be("example.invalid");
        body["spaces"]!.AsArray().Select(s => s!.GetValue<string>()).Should().BeEquivalentTo(new[] { "~personal", "DEMO" });
    }

    [Fact]
    public async Task Pages_of_a_space_not_on_the_allow_list_are_refused_with_no_mcp_call()
    {
        var mcp = new CountingMcp();
        using var factory = Build(mcp);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/confluence/pages?space=OTHER", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        mcp.ListCalls.Should().Be(0);
    }

    [Fact]
    public async Task Pages_carry_the_full_page_url_that_the_summary_endpoint_accepts()
    {
        using var factory = Build(new CountingMcp());
        using var client = factory.CreateClient();

        var rows = await client.GetFromJsonAsync<JsonArray>("/api/v1/confluence/pages?space=DEMO", TestContext.Current.CancellationToken);

        rows.Should().ContainSingle();
        var row = rows![0]!.AsObject();
        row["pageId"]!.GetValue<string>().Should().Be("42");
        row["title"]!.GetValue<string>().Should().Be("Login");
        row["summaryUrl"]!.GetValue<string>().Should().Be("https://example.invalid/wiki/spaces/DEMO/pages/42");
    }

    [Fact]
    public async Task A_listing_that_hits_the_cap_is_reported_as_bad_gateway_not_cut_short()
    {
        using var factory = Build(new CountingMcp { Fail = true });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/confluence/pages?space=DEMO", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    private static WebApplicationFactory<Program> Build(CountingMcp mcp)
    {
        var root = Path.Combine(Path.GetTempPath(), "rs-confluence-pages-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("App:ConfluenceHost", "example.invalid");
            builder.UseSetting("App:ConfluenceSpaces:0", "~personal");
            builder.UseSetting("App:ConfluenceSpaces:1", "DEMO");
            builder.UseSetting("App:DatabasePath", Path.Combine(root, "jobs.db"));
            builder.ConfigureServices(services => services.AddSingleton<IMcpClient>(mcp));
        });
    }

    private sealed class CountingMcp : IMcpClient
    {
        public int ListCalls { get; private set; }
        public bool Fail { get; init; }

        public Task<IReadOnlyList<McpPageSummary>> ListPagesAsync(string space, CancellationToken ct)
        {
            ListCalls++;
            if (Fail)
                throw new McpToolException("the space has 50 or more pages; listing is capped at 50 in v0.9 and would be truncated");
            IReadOnlyList<McpPageSummary> pages =
            [
                new McpPageSummary("42", "Login", "https://example.invalid/spaces/DEMO/pages/42", DateTimeOffset.UnixEpoch),
            ];
            return Task.FromResult(pages);
        }

        public Task<bool> PageIsInSpaceAsync(string pageId, string space, CancellationToken ct) => throw new NotSupportedException();

        public Task<McpPage> GetPageAsync(string pageId, bool asMarkdown, CancellationToken ct) => throw new NotSupportedException();
    }
}
