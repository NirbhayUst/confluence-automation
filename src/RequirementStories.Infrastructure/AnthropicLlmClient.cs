using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using RequirementStories.Application.Generation;

namespace RequirementStories.Infrastructure;

// NFR-03: up to 3 attempts with exponential backoff on rate limits and server errors.
// FR-CFG-02: the API key is sent only as a request header and is never logged.
public sealed class AnthropicLlmClient : ILlmClient
{
    private const int MaxAttempts = 3;
    private const string Version = "2023-06-01";
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly TimeSpan _retryDelay;

    public AnthropicLlmClient(HttpClient http, string apiKey, TimeSpan? retryDelay = null)
    {
        _http = http;
        _apiKey = apiKey;
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(2);
    }

    public async Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = 4096,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
        };

        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/messages")
            {
                Content = JsonContent.Create(body),
            };
            request.Headers.Add("x-api-key", _apiKey);
            request.Headers.Add("anthropic-version", Version);

            using var response = await _http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                var payload = await response.Content.ReadFromJsonAsync<JsonObject>(ct)
                    ?? throw new InvalidOperationException("empty response from the model service");
                return payload["content"]!.AsArray()[0]!["text"]!.GetValue<string>();
            }

            var retryable = response.StatusCode == HttpStatusCode.TooManyRequests
                || (int)response.StatusCode >= 500;
            if (!retryable || attempt >= MaxAttempts)
                throw new HttpRequestException($"model service returned {(int)response.StatusCode}", null, response.StatusCode);

            await Task.Delay(TimeSpan.FromTicks(_retryDelay.Ticks * (1L << (attempt - 1))), ct);
        }
    }
}
