using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests.Generation;

// FR-GEN-08, FR-SEC-03, FR-CFG-02: the Groq client (OpenAI-compatible chat API). Ruling (Task 11): placed in
// IntegrationTests because the client is in Infrastructure.
public class GroqLlmClientTests
{
    private const string Key = "test-key-not-real";

    private static (GroqLlmClient client, FakeHandler handler) Build(params Func<HttpRequestMessage, HttpResponseMessage>[] replies)
    {
        var queue = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(replies);
        var handler = new FakeHandler(r => Task.FromResult(queue.Count > 0 ? queue.Dequeue()(r) : Ok("ok")));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/v1/") };
        return (new GroqLlmClient(http, Key, retryDelay: TimeSpan.Zero), handler);
    }

    [Fact]
    public async Task Request_is_post_chat_completions_with_bearer_key_and_json_mode()
    {
        var (client, handler) = Build();

        await client.CompleteAsync("prompt text", "llama-3.3-70b-versatile", CancellationToken.None);

        handler.Last!.Method.Should().Be(HttpMethod.Post);
        handler.Last.RequestUri!.AbsolutePath.Should().Be("/openai/v1/chat/completions");
        handler.Last.Headers.Authorization!.ToString().Should().Be("Bearer " + Key);
        var body = JsonNode.Parse(handler.LastBody!)!.AsObject();
        body["model"]!.GetValue<string>().Should().Be("llama-3.3-70b-versatile");
        body["temperature"]!.GetValue<int>().Should().Be(0);
        body["response_format"].Should().BeNull("the consolidation reply is marked text, not JSON");
        body["max_completion_tokens"]!.GetValue<int>().Should().Be(3000, "the output is capped to stay under the per-minute limit");
        body["reasoning_effort"]!.GetValue<string>().Should().Be("low", "less reasoning means shorter, faster replies");
        body["messages"]![0]!["content"]!.GetValue<string>().Should().Be("prompt text");
    }

    [Fact]
    public async Task Returns_message_content()
    {
        var (client, _) = Build(_ => Ok("{\"summary\":\"hello\"}"));

        var reply = await client.CompleteAsync("p", "m", CancellationToken.None);

        reply.Should().Be("{\"summary\":\"hello\"}");
    }

    [Fact]
    public async Task Rate_limit_is_retried_then_succeeds()
    {
        var (client, handler) = Build(_ => new HttpResponseMessage((HttpStatusCode)429), _ => Ok("done"));

        var reply = await client.CompleteAsync("p", "m", CancellationToken.None);

        reply.Should().Be("done");
        handler.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task Rate_limit_waits_for_the_retry_after_the_server_names()
    {
        var waits = new List<TimeSpan>();
        var replies = new Queue<HttpResponseMessage>([RateLimited(r => r.Headers.Add("retry-after", "7")), Ok("done")]);
        var client = ClientRecordingWaits(replies, waits);

        await client.CompleteAsync("p", "m", CancellationToken.None);

        waits.Should().Equal(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task Rate_limit_without_retry_after_uses_the_token_reset_header()
    {
        var waits = new List<TimeSpan>();
        var replies = new Queue<HttpResponseMessage>([RateLimited(r => r.Headers.Add("x-ratelimit-reset-tokens", "1m2.5s")), Ok("done")]);
        var client = ClientRecordingWaits(replies, waits);

        await client.CompleteAsync("p", "m", CancellationToken.None);

        waits.Should().Equal(TimeSpan.FromSeconds(62.5));
    }

    [Fact]
    public async Task Rate_limit_without_either_header_falls_back_to_doubling_backoff()
    {
        var waits = new List<TimeSpan>();
        var replies = new Queue<HttpResponseMessage>([RateLimited(_ => { }), RateLimited(_ => { }), Ok("done")]);
        var client = ClientRecordingWaits(replies, waits);

        await client.CompleteAsync("p", "m", CancellationToken.None);

        waits.Should().Equal(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(40));
    }

    [Fact]
    public async Task A_very_long_server_wait_is_capped()
    {
        var waits = new List<TimeSpan>();
        var replies = new Queue<HttpResponseMessage>([RateLimited(r => r.Headers.Add("retry-after", "3600")), Ok("done")]);
        var client = ClientRecordingWaits(replies, waits);

        await client.CompleteAsync("p", "m", CancellationToken.None);

        waits.Should().Equal(TimeSpan.FromMinutes(3));
    }

    [Theory]
    [InlineData("7.66s", 7660)]
    [InlineData("1m2.5s", 62500)]
    [InlineData("450ms", 450)]
    [InlineData("2m", 120000)]
    [InlineData("1h0m0s", 3600000)]
    public void Durations_in_groq_format_are_parsed(string text, int expectedMs)
    {
        GroqLlmClient.TryParseDuration(text, out var value).Should().BeTrue();
        value.Should().Be(TimeSpan.FromMilliseconds(expectedMs));
    }

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("5")]
    public void Unreadable_durations_are_rejected(string text) =>
        GroqLlmClient.TryParseDuration(text, out _).Should().BeFalse();

    [Fact]
    public async Task Before_any_rate_limit_headers_are_seen_calls_are_not_paced()
    {
        var waits = new List<TimeSpan>();
        var client = ClientRecordingWaits(new Queue<HttpResponseMessage>([Ok("a"), Ok("b")]), waits);

        await client.CompleteAsync("p", "m", CancellationToken.None);
        await client.CompleteAsync("p", "m", CancellationToken.None);

        waits.Should().BeEmpty();
    }

    [Fact]
    public async Task A_call_that_does_not_fit_the_tokens_left_waits_for_the_refill()
    {
        // Limit 6,000 a minute refills 100 a second. 1,000 left, and a call needs about 3,000: a 20-second wait.
        var waits = new List<TimeSpan>();
        var client = ClientRecordingWaits(new Queue<HttpResponseMessage>([WithAllowance(Ok("a"), 6000, 1000), Ok("b")]), waits);

        await client.CompleteAsync("p", "m", CancellationToken.None);
        await client.CompleteAsync("p", "m", CancellationToken.None);

        waits.Should().ContainSingle().Which.TotalSeconds.Should().BeApproximately(20, 0.5);
    }

    [Fact]
    public async Task Parallel_calls_share_the_allowance_so_only_the_one_that_does_not_fit_waits()
    {
        // 4,000 left: the first parallel call takes about 3,000, so the second has to wait for the rest.
        var waits = new List<TimeSpan>();
        var client = ClientRecordingWaits(
            new Queue<HttpResponseMessage>([WithAllowance(Ok("prime"), 6000, 4000), Ok("a"), Ok("b")]), waits);
        await client.CompleteAsync("p", "m", CancellationToken.None);

        await Task.WhenAll(
            Task.Run(() => client.CompleteAsync("p", "m", CancellationToken.None)),
            Task.Run(() => client.CompleteAsync("p", "m", CancellationToken.None)));

        waits.Should().ContainSingle().Which.TotalSeconds.Should().BeApproximately(20, 0.5);
    }

    [Fact]
    public void The_estimate_counts_the_prompt_and_the_output_cap()
    {
        GroqLlmClient.EstimateTokens(new string('x', 9000)).Should().Be(3000 + 3000);
    }

    private static HttpResponseMessage WithAllowance(HttpResponseMessage response, int limit, int remaining)
    {
        response.Headers.Add("x-ratelimit-limit-tokens", limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        response.Headers.Add("x-ratelimit-remaining-tokens", remaining.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return response;
    }

    private static GroqLlmClient ClientRecordingWaits(Queue<HttpResponseMessage> replies, List<TimeSpan> waits)
    {
        // Parallel tests send from two threads, so the reply queue and the wait list are guarded.
        var handler = new FakeHandler(_ => { lock (replies) return Task.FromResult(replies.Dequeue()); });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/v1/") };
        return new GroqLlmClient(http, Key, retryDelay: TimeSpan.FromSeconds(20), delay: (wait, _) =>
        {
            lock (waits) waits.Add(wait);
            return Task.CompletedTask;
        });
    }

    private static HttpResponseMessage RateLimited(Action<HttpResponseMessage> configure)
    {
        var response = new HttpResponseMessage((HttpStatusCode)429);
        configure(response);
        return response;
    }

    [Fact]
    public async Task Missing_key_fails_without_sending_anything()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("should not be called"));
        var client = new GroqLlmClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/v1/") }, "", retryDelay: TimeSpan.Zero);

        var act = () => client.CompleteAsync("p", "m", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*GROQ_API_KEY*");
        handler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Error_status_names_the_code_and_leaks_neither_key_nor_prompt()
    {
        var (client, _) = Build(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var act = () => client.CompleteAsync("secret prompt body", "m", CancellationToken.None);

        var error = await act.Should().ThrowAsync<HttpRequestException>();
        error.Which.Message.Should().Contain("401").And.NotContain("secret prompt body").And.NotContain(Key);
    }

    [Fact]
    public async Task Client_timeout_is_reported_as_HttpRequestException()
    {
        var handler = new FakeHandler(_ => throw new TaskCanceledException("timed out"));
        var client = new GroqLlmClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/v1/") }, Key, retryDelay: TimeSpan.Zero);

        var act = () => client.CompleteAsync("p", "m", CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("*timed out*");
    }

    private static HttpResponseMessage Ok(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":" + System.Text.Json.JsonSerializer.Serialize(content) + "}}]}",
            System.Text.Encoding.UTF8, "application/json"),
    };


    private sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }
        public int CallCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            CallCount++;
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return await respond(request);
        }
    }
}
