using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Application.Generation;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests.Generation;

// FR-GEN-08: the local model client. Ruling (Task 2): placed in IntegrationTests because the client is in
// Infrastructure and UnitTests may reference only Domain and Application (ProjectReferenceRulesTests).
public class OllamaLlmClientTests
{
    private const string Schema = """{"type":"object","properties":{"summary":{"type":"string"}}}""";

    private static (OllamaLlmClient client, FakeHandler handler) Build(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FakeHandler(r => Task.FromResult(respond(r)));
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") };
        return (new OllamaLlmClient(http, Schema), handler);
    }

    [Fact]
    public async Task Request_is_post_api_chat_with_stream_false_and_schema_format()
    {
        var (client, handler) = Build(_ => Ok("{\"summary\":\"x\"}"));

        await client.CompleteAsync("prompt text", "qwen3:8b", CancellationToken.None);

        handler.Last!.Method.Should().Be(HttpMethod.Post);
        handler.Last.RequestUri!.AbsolutePath.Should().Be("/api/chat");
        var body = JsonNode.Parse(handler.LastBody!)!.AsObject();
        body["model"]!.GetValue<string>().Should().Be("qwen3:8b");
        body["stream"]!.GetValue<bool>().Should().BeFalse();
        body["format"]!["properties"]!["summary"].Should().NotBeNull();
        body["options"]!["temperature"]!.GetValue<int>().Should().Be(0);
    }

    [Fact]
    public async Task Returns_message_content()
    {
        var (client, _) = Build(_ => Ok("{\"summary\":\"hello\"}"));

        var reply = await client.CompleteAsync("p", "m", CancellationToken.None);

        reply.Should().Be("{\"summary\":\"hello\"}");
    }

    [Fact]
    public async Task Non_success_status_throws_with_status_only_and_no_prompt()
    {
        var (client, _) = Build(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var act = () => client.CompleteAsync("secret prompt body", "m", CancellationToken.None);

        var error = await act.Should().ThrowAsync<HttpRequestException>();
        error.Which.Message.Should().Contain("500").And.NotContain("secret prompt body");
    }

    [Fact]
    public async Task Connection_refused_propagates_as_HttpRequestException()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("connection refused"));
        var client = new OllamaLlmClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") }, Schema);

        var act = () => client.CompleteAsync("p", "m", CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    // Reviewer finding 3: HttpClient's own timeout surfaces as TaskCanceledException. It must reach the job as a
    // generation failure, not as a cancellation that leaves the job in flight.
    [Fact]
    public async Task Client_timeout_is_reported_as_HttpRequestException()
    {
        var handler = new FakeHandler(_ => throw new TaskCanceledException("timed out"));
        var client = new OllamaLlmClient(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434") }, Schema);

        var act = () => client.CompleteAsync("p", "m", CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*timed out*");
    }

    private static HttpResponseMessage Ok(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent("{\"message\":{\"role\":\"assistant\",\"content\":" + System.Text.Json.JsonSerializer.Serialize(content) + "}}",
            System.Text.Encoding.UTF8, "application/json"),
    };

    private sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return await respond(request);
        }
    }
}
