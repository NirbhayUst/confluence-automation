using System.Text.Json.Nodes;

namespace RequirementStories.Infrastructure;

// FR-SRC-05, FR-SRC-08: a minimal MCP client over newline-delimited JSON-RPC 2.0. One call at a time.
// Review focus 4: a call that exceeds the timeout faults the client, so a hung server cannot block later calls.
public sealed class StdioMcpClient(IMcpTransport transport, TimeSpan callTimeout) : IAsyncDisposable
{
    // Ruling (Task 5): pinned to 2025-11-25, the latest revision the installed mcp-atlassian library reports. The
    // Task 4 value 2025-06-18 is not listed there, so it is replaced rather than negotiated.
    private const string ProtocolVersion = "2025-11-25";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;
    private bool _faulted;
    private long _nextId = 1;

    public async Task<string> CallToolAsync(string toolName, JsonObject arguments, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_faulted)
                throw new McpToolException($"tool {toolName}: the MCP connection is faulted after an earlier timeout");

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(callTimeout);
            try
            {
                await EnsureInitializedAsync(deadline.Token);

                var id = _nextId++;
                await SendAsync(new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = id,
                    ["method"] = "tools/call",
                    ["params"] = new JsonObject { ["name"] = toolName, ["arguments"] = arguments },
                }, deadline.Token);

                var response = await ReadResponseAsync(id, deadline.Token);
                if (response["error"] is JsonObject error)
                    throw new McpToolException($"tool {toolName} failed: {error["message"]?.GetValue<string>()}");

                var result = response["result"]!.AsObject();
                var text = ContentText(result);
                if (result["isError"]?.GetValue<bool>() == true)
                    throw new McpToolException($"tool {toolName} returned an error: {text}");
                return text;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                _faulted = true;
                throw new McpToolException($"tool {toolName} timed out after {callTimeout.TotalSeconds:0} seconds");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync() => await transport.DisposeAsync();

    private async Task EnsureInitializedAsync(CancellationToken ct)
    {
        if (_initialized)
            return;

        var id = _nextId++;
        await SendAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = "initialize",
            ["params"] = new JsonObject
            {
                ["protocolVersion"] = ProtocolVersion,
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "requirement-stories", ["version"] = "0.9.0" },
            },
        }, ct);

        var response = await ReadResponseAsync(id, ct);
        if (response["error"] is not null)
            throw new McpToolException("the MCP server rejected the handshake");

        await SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }, ct);
        _initialized = true;
    }

    private Task SendAsync(JsonObject message, CancellationToken ct) => transport.SendLineAsync(message.ToJsonString(), ct);

    // Skips notifications and replies to other ids, so only the reply to our request is returned.
    private async Task<JsonObject> ReadResponseAsync(long id, CancellationToken ct)
    {
        while (true)
        {
            var line = await transport.ReadLineAsync(ct);
            if (line is null)
                throw new McpToolException("the MCP server closed the connection");
            if (line.Trim().Length == 0)
                continue;

            var message = JsonNode.Parse(line)?.AsObject();
            if (message is not null
                && message["id"] is JsonValue idValue
                && idValue.TryGetValue<long>(out var got)
                && got == id)
                return message;
        }
    }

    // Concatenates the text items of a tool result. Other item types are not used by v0.9.
    private static string ContentText(JsonObject result)
    {
        if (result["content"] is not JsonArray items)
            return string.Empty;
        return string.Concat(items
            .OfType<JsonObject>()
            .Where(item => item["type"]?.GetValue<string>() == "text")
            .Select(item => item["text"]?.GetValue<string>() ?? string.Empty));
    }
}

// The error carries the tool name and the server's message, never the arguments (FR-SEC-01, review focus 1).
public sealed class McpToolException(string message) : Exception(message);
