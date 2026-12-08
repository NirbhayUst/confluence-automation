using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests.Mcp;

// The Confluence tools mapped onto IMcpClient. Synthetic fixtures only.
// Tool names and argument names were confirmed against the installed mcp-atlassian 0.24.6 tools/list.
public class ConfluenceMcpClientTests
{
    private const string PageText = """
        {"metadata":{"id":"111","title":"Alpha","url":"https://example.invalid/wiki/spaces/DEMO/pages/111",
          "updated":"2026-11-19 13:10:29 India Standard Time","space":{"key":"DEMO"},
          "content":{"value":"<p>Users sign in.</p>","format":"storage"}}}
        """;

    [Fact]
    public async Task Get_page_returns_body_and_space_key()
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
    }

    [Fact]
    public async Task Children_query_uses_the_parent_operator_and_returns_pages_and_folders()
    {
        const string text = """
            [{"id":"2162689","type":"folder","title":"Functional","url":"u1","space":{"key":"~ABC"}},
             {"id":"1114121","type":"page","title":"functional Document","url":"u2","space":{"key":"~ABC"}}]
            """;
        var (client, transport) = Build(text);

        var children = await client.GetChildrenAsync("2064385", CancellationToken.None);

        ToolArguments(transport, "confluence_search")["query"]!.GetValue<string>().Should().Be("parent = 2064385");
        children.Select(c => (c.Id, c.Type)).Should().Equal(("2162689", "folder"), ("1114121", "page"));
    }

    // A full result may be cut off; the search has no paging parameter, so it must be an error.
    [Fact]
    public async Task Children_at_the_search_limit_are_an_error_not_a_silent_cut()
    {
        var items = string.Join(",", Enumerable.Range(1, ConfluenceMcpClient.SearchLimit).Select(i =>
            "{\"id\":\"" + i + "\",\"type\":\"page\",\"title\":\"T\",\"url\":\"u\",\"space\":{\"key\":\"DEMO\"}}"));
        var (client, _) = Build("[" + items + "]");

        var act = () => client.GetChildrenAsync("1", CancellationToken.None);

        await act.Should().ThrowAsync<McpToolException>().WithMessage("*50*");
    }

    [Fact]
    public async Task Find_in_space_matches_id_and_space()
    {
        const string text = """[{"id":"2064385","type":"folder","title":"CashPayment","url":"u","space":{"key":"~ABC"}}]""";
        var (client, transport) = Build(text);

        var node = await client.FindInSpaceAsync("2064385", "~ABC", CancellationToken.None);

        node!.Title.Should().Be("CashPayment");
        ToolArguments(transport, "confluence_search")["query"]!.GetValue<string>().Should().Be("id = 2064385 AND space = \"~ABC\"");
    }

    [Fact]
    public async Task Find_in_space_returns_null_when_the_node_is_in_another_space()
    {
        const string text = """[{"id":"2064385","type":"folder","title":"X","url":"u","space":{"key":"DEMO"}}]""";
        var (client, _) = Build(text);

        (await client.FindInSpaceAsync("2064385", "~ABC", CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Labels_are_read_from_name_fields()
    {
        var (client, _) = Build("""[{"id":"1","name":"superseded"},{"id":"2","name":"reviewed"}]""");

        var labels = await client.GetLabelsAsync("9", CancellationToken.None);

        labels.Should().Equal("superseded", "reviewed");
    }

    [Fact]
    public async Task Attachments_are_read_from_the_result_object()
    {
        const string text = """
            {"success":true,"attachments":[{"id":"att-1","title":"flow.docx","media_type":"application/vnd.openxmlformats","file_size":1200}],"total":1}
            """;
        var (client, transport) = Build(text);

        var attachments = await client.GetAttachmentsAsync("111", CancellationToken.None);

        attachments.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new McpAttachment("att-1", "flow.docx", "application/vnd.openxmlformats", 1200));
        ToolArguments(transport, "confluence_get_attachments")["content_id"]!.GetValue<string>().Should().Be("111");
    }

    [Fact]
    public async Task Download_decodes_base64_content()
    {
        var (client, _) = Build("""{"content_base64":"aGVsbG8="}""");

        var bytes = await client.DownloadAttachmentAsync("att-1", CancellationToken.None);

        System.Text.Encoding.UTF8.GetString(bytes).Should().Be("hello");
    }

    [Fact]
    public async Task Download_in_an_unknown_format_is_an_error()
    {
        var (client, _) = Build("""{"path":"/tmp/x"}""");

        var act = () => client.DownloadAttachmentAsync("att-1", CancellationToken.None);

        await act.Should().ThrowAsync<McpToolException>();
    }

    [Fact]
    public void Parses_updated_with_zone_name()
    {
        ConfluenceMcpClient.ParseUpdated("2026-11-19 13:10:29 India Standard Time")
            .Should().Be(new DateTimeOffset(2026, 11, 19, 13, 10, 29, TimeSpan.FromHours(5.5)));
    }

    [Fact]
    public void Unknown_zone_falls_back_to_UTC()
    {
        ConfluenceMcpClient.ParseUpdated("2026-11-19 10:00:00 Made Up Time")
            .Should().Be(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero));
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
