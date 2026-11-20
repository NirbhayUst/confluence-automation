using System.Diagnostics;
using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests.Mcp;

// FR-SRC-05, FR-SRC-08: the MCP client. Ruling (Task 4): placed in IntegrationTests because the client is in
// Infrastructure and UnitTests may reference only Domain and Application.
public class StdioMcpClientTests
{
    private static JsonObject Args(string query) => new() { ["query"] = query };

    [Fact]
    public async Task Handshake_sends_initialize_then_initialized_notification_once()
    {
        var transport = new ScriptedTransport(Answer(content: "ok"));
        await using var client = new StdioMcpClient(transport, TimeSpan.FromSeconds(5));

        await client.CallToolAsync("confluence_search", Args("a"), CancellationToken.None);
        await client.CallToolAsync("confluence_search", Args("b"), CancellationToken.None);

        var methods = transport.Sent.Select(s => JsonNode.Parse(s)!["method"]!.GetValue<string>()).ToList();
        methods.Should().Equal("initialize", "notifications/initialized", "tools/call", "tools/call");
    }

    [Fact]
    public async Task Call_returns_text_of_content_items()
    {
        var transport = new ScriptedTransport(Answer(content: "a", content2: "b"));
        await using var client = new StdioMcpClient(transport, TimeSpan.FromSeconds(5));

        var text = await client.CallToolAsync("confluence_get_page", Args("x"), CancellationToken.None);

        text.Should().Be("ab");
    }

    [Fact]
    public async Task Ignores_notifications_and_matches_response_by_id()
    {
        var transport = new ScriptedTransport(msg =>
        {
            var node = JsonNode.Parse(msg)!;
            if (node["method"]?.GetValue<string>() == "initialize")
                return [Result(node["id"]!.GetValue<long>(), "{}")];
            if (node["method"]?.GetValue<string>() == "tools/call")
                return
                [
                    "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/message\",\"params\":{}}",
                    "{\"jsonrpc\":\"2.0\",\"id\":999,\"result\":{\"content\":[{\"type\":\"text\",\"text\":\"wrong\"}]}}",
                    Result(node["id"]!.GetValue<long>(), "right"),
                ];
            return [];
        });
        await using var client = new StdioMcpClient(transport, TimeSpan.FromSeconds(5));

        var text = await client.CallToolAsync("confluence_search", Args("x"), CancellationToken.None);

        text.Should().Be("right");
    }

    [Fact]
    public async Task Tool_error_throws_without_echoing_arguments()
    {
        var transport = new ScriptedTransport(msg =>
        {
            var node = JsonNode.Parse(msg)!;
            if (node["method"]?.GetValue<string>() == "initialize")
                return [Result(node["id"]!.GetValue<long>(), "{}")];
            if (node["method"]?.GetValue<string>() == "tools/call")
                return ["{\"jsonrpc\":\"2.0\",\"id\":" + node["id"]!.GetValue<long>()
                    + ",\"result\":{\"isError\":true,\"content\":[{\"type\":\"text\",\"text\":\"not allowed\"}]}}"];
            return [];
        });
        await using var client = new StdioMcpClient(transport, TimeSpan.FromSeconds(5));

        var act = () => client.CallToolAsync("confluence_search", Args("SECRET-ARG-VALUE"), CancellationToken.None);

        var error = await act.Should().ThrowAsync<McpToolException>();
        error.Which.Message.Should().Contain("confluence_search").And.NotContain("SECRET-ARG-VALUE");
    }

    [Fact]
    public async Task Timeout_throws_and_blocks_further_calls()
    {
        // The server answers the handshake, then never answers tools/call.
        var transport = new ScriptedTransport(msg =>
        {
            var node = JsonNode.Parse(msg)!;
            return node["method"]?.GetValue<string>() == "initialize"
                ? [Result(node["id"]!.GetValue<long>(), "{}")]
                : [];
        });
        await using var client = new StdioMcpClient(transport, TimeSpan.FromMilliseconds(200));

        var first = () => client.CallToolAsync("confluence_search", Args("x"), CancellationToken.None);
        await first.Should().ThrowAsync<McpToolException>().WithMessage("*timed out*");

        var second = () => client.CallToolAsync("confluence_search", Args("y"), CancellationToken.None);
        await second.Should().ThrowAsync<McpToolException>().WithMessage("*faulted*");
    }

    // A reply to every request: the handshake succeeds, and tools/call returns the given texts.
    private static Func<string, IEnumerable<string>> Answer(string content, string? content2 = null) => msg =>
    {
        var node = JsonNode.Parse(msg)!;
        var id = node["id"]?.GetValue<long>();
        if (id is null)
            return [];
        if (node["method"]?.GetValue<string>() == "initialize")
            return [Result(id.Value, "{}")];
        var items = "{\"type\":\"text\",\"text\":\"" + content + "\"}"
            + (content2 is null ? "" : ",{\"type\":\"text\",\"text\":\"" + content2 + "\"}");
        return ["{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"result\":{\"content\":[" + items + "]}}"];
    };

    private static string Result(long id, string textOrJson) =>
        "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"result\":{\"content\":[{\"type\":\"text\",\"text\":\""
        + textOrJson.Replace("\"", "\\\"") + "\"}]}}";

    // An in-memory transport. Each sent line produces replies queued for ReadLineAsync; with no reply queued,
    // ReadLineAsync waits until cancelled, which models a hung server.
    private sealed class ScriptedTransport(Func<string, IEnumerable<string>> respond) : IMcpTransport
    {
        private readonly Queue<string> _replies = new();
        public List<string> Sent { get; } = [];

        public Task SendLineAsync(string json, CancellationToken ct)
        {
            Sent.Add(json);
            foreach (var reply in respond(json))
                _replies.Enqueue(reply);
            return Task.CompletedTask;
        }

        public async Task<string?> ReadLineAsync(CancellationToken ct)
        {
            if (_replies.Count > 0)
                return _replies.Dequeue();
            await Task.Delay(Timeout.Infinite, ct);
            return null;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
