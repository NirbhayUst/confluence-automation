using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// NFR-03: LLM calls retry (max 3 attempts) and respect rate limits. FR-CFG-02: the key is sent as a header only.
public class AnthropicLlmClientTests
{
    private sealed class ScriptedHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct));
            return _responses.Dequeue();
        }
    }

    private static HttpResponseMessage Ok(string text) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        }.ToJsonString(), Encoding.UTF8, "application/json"),
    };

    [Fact]
    public async Task Sends_key_as_header_and_returns_text()
    {
        var handler = new ScriptedHandler(Ok("{\"summary\":\"x\"}"));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") };
        var client = new AnthropicLlmClient(http, apiKey: "test-key", retryDelay: TimeSpan.Zero);

        var text = await client.CompleteAsync("prompt", "claude-sonnet-5-5", CancellationToken.None);

        text.Should().Be("{\"summary\":\"x\"}");
        handler.Requests[0].Headers.GetValues("x-api-key").Should().ContainSingle().Which.Should().Be("test-key");
        handler.Requests[0].Headers.GetValues("anthropic-version").Should().NotBeEmpty();
        JsonNode.Parse(handler.Bodies[0])!["model"]!.GetValue<string>().Should().Be("claude-sonnet-5-5");
    }

    [Fact]
    public async Task Retries_after_rate_limit_then_succeeds()
    {
        var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        var handler = new ScriptedHandler(limited, Ok("done"));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") };
        var client = new AnthropicLlmClient(http, apiKey: "test-key", retryDelay: TimeSpan.Zero);

        var text = await client.CompleteAsync("prompt", "claude-sonnet-5-5", CancellationToken.None);

        text.Should().Be("done");
        handler.Requests.Should().HaveCount(2);
    }
}
