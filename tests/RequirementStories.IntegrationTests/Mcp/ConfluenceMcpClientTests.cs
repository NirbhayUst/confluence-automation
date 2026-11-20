using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests.Mcp;

// FR-SRC-05, FR-SRC-09: the Confluence mapping onto two MCP tools. Synthetic fixtures only.
// Ruling (Task 5): placed in IntegrationTests because the client is in Infrastructure (ProjectReferenceRulesTests).
public class ConfluenceMcpClientTests
{
    private const string SearchText = """
        [
          {"id":"111","title":"Alpha","url":"https://example.invalid/wiki/spaces/DEMO/pages/111","updated":"2026-11-19 13:10:29 India Standard Time","space":{"key":"DEMO"}},
          {"id":"222","title":"Beta","url":"https://example.invalid/wiki/spaces/DEMO/pages/222","updated":"2026-11-18 09:00:00 UTC","space":{"key":"DEMO"}}
        ]
        """;

    private const string PageText = """
        {"metadata":{"id":"111","title":"Alpha","url":"https://example.invalid/wiki/spaces/DEMO/pages/111",
          "updated":"2026-11-19 13:10:29 India Standard Time","space":{"key":"DEMO"},
          "content":{"value":"<p>Users sign in.</p>","format":"storage"}}}
        """;

    [Fact]
    public async Task Parses_search_results_to_summaries()
    {
        var (client, _) = Build(SearchText);

        var pages = await client.ListPagesAsync("DEMO", CancellationToken.None);

        pages.Select(p => (p.PageId, p.Title)).Should().Equal(("111", "Alpha"), ("222", "Beta"));
        pages[0].Url.Should().Be("https://example.invalid/wiki/spaces/DEMO/pages/111");
    }

    [Fact]
    public async Task Parses_updated_with_zone_name()
    {
        var (client, _) = Build(SearchText);

        var pages = await client.ListPagesAsync("DEMO", CancellationToken.None);

        pages[0].LastModified.Should().Be(new DateTimeOffset(2026, 11, 19, 13, 10, 29, TimeSpan.FromHours(5.5)));
    }

    [Fact]
    public async Task Unknown_zone_falls_back_to_UTC()
    {
        const string text = """[{"id":"9","title":"Gamma","url":"u","updated":"2026-11-19 10:00:00 Made Up Time","space":{"key":"DEMO"}}]""";
        var (client, _) = Build(text);

        var pages = await client.ListPagesAsync("DEMO", CancellationToken.None);

        pages[0].LastModified.Should().Be(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Get_page_returns_storage_body_and_space_key()
    {
        var (client, _) = Build(PageText);

        var page = await client.GetPageAsync("111", asMarkdown: false, CancellationToken.None);

        page.PageId.Should().Be("111");
        page.SpaceKey.Should().Be("DEMO");
        page.Body.Should().Be("<p>Users sign in.</p>");
    }

    [Fact]
    public async Task Get_page_passes_asMarkdown_flag_to_the_tool()
    {
        var (client, transport) = Build(PageText);

        await client.GetPageAsync("111", asMarkdown: true, CancellationToken.None);

        var args = ToolArguments(transport, "confluence_get_page");
        args["convert_to_markdown"]!.GetValue<bool>().Should().BeTrue();
        args["page_id"]!.GetValue<string>().Should().Be("111");
        args["include_metadata"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task Search_quotes_space_key_and_sends_filter_and_limit()
    {
        var (client, transport) = Build("[]");

        await client.ListPagesAsync("~ABC", CancellationToken.None);

        var args = ToolArguments(transport, "confluence_search");
        args["query"]!.GetValue<string>().Should().Be("space = \"~ABC\" AND type = page");
        args["spaces_filter"]!.GetValue<string>().Should().Be("~ABC");
        args["limit"]!.GetValue<int>().Should().Be(50);
    }

    // Reviewer finding 8: a listing that fills the page limit may be truncated. It must be an error, not a silent cut.
    [Fact]
    public async Task Listing_at_the_page_limit_is_an_error_not_silent_truncation()
    {
        var items = string.Join(",", Enumerable.Range(1, 50).Select(i =>
            "{\"id\":\"" + i + "\",\"title\":\"T" + i + "\",\"url\":\"u\",\"updated\":\"2026-11-19 10:00:00 UTC\",\"space\":{\"key\":\"DEMO\"}}"));
        var (client, _) = Build("[" + items + "]");

        var act = () => client.ListPagesAsync("DEMO", CancellationToken.None);

        await act.Should().ThrowAsync<McpToolException>().WithMessage("*50*");
    }

    // Reviewer finding 7: the URL path checks the page's real space with a search that returns no body.
    [Fact]
    public async Task Page_in_space_check_searches_by_id_and_space_without_reading_the_body()
    {
        var (client, transport) = Build("[{\"id\":\"111\"}]");

        var inSpace = await client.PageIsInSpaceAsync("111", "DEMO", CancellationToken.None);

        inSpace.Should().BeTrue();
        var args = ToolArguments(transport, "confluence_search");
        args["query"]!.GetValue<string>().Should().Be("id = 111 AND space = \"DEMO\"");
        transport.Sent.Should().NotContain(s => s.Contains("confluence_get_page"));
    }

    private static (ConfluenceMcpClient client, ToolTransport transport) Build(string toolText)
    {
        var transport = new ToolTransport(toolText);
        var stdio = new StdioMcpClient(transport, TimeSpan.FromSeconds(5));
        return (new ConfluenceMcpClient(stdio), transport);
    }

    private static JsonObject ToolArguments(ToolTransport transport, string toolName)
    {
        var call = transport.Sent
            .Select(s => JsonNode.Parse(s)!.AsObject())
            .Single(m => m["method"]?.GetValue<string>() == "tools/call" && m["params"]!["name"]!.GetValue<string>() == toolName);
        return call["params"]!["arguments"]!.AsObject();
    }

    // Answers the handshake and returns the same text for every tools/call. Records what was sent.
    private sealed class ToolTransport(string toolText) : IMcpTransport
    {
        private readonly Queue<string> _replies = new();
        public List<string> Sent { get; } = [];

        public Task SendLineAsync(string json, CancellationToken ct)
        {
            Sent.Add(json);
            var message = JsonNode.Parse(json)!.AsObject();
            if (message["id"] is null)
                return Task.CompletedTask;
            var id = message["id"]!.GetValue<long>();
            var result = message["method"]!.GetValue<string>() == "initialize"
                ? new JsonObject { ["protocolVersion"] = "2025-11-25", ["capabilities"] = new JsonObject() }
                : new JsonObject
                {
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = toolText }),
                };
            _replies.Enqueue(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString());
            return Task.CompletedTask;
        }

        public Task<string?> ReadLineAsync(CancellationToken ct) =>
            Task.FromResult<string?>(_replies.Count > 0 ? _replies.Dequeue() : null);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
