using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using RequirementStories.Application.Generation;

namespace RequirementStories.Infrastructure;

// FR-GEN-08, FR-SEC-03, FR-CFG-02, A3: Groq's OpenAI-compatible chat API. Owner decision 2026-11-20: Groq replaces the
// local Ollama model. Page text leaves the company network, so compliance confirmation is open (A20).
// The key is sent only in the bearer header. It is never logged, and it never appears in an error message.
public sealed class GroqLlmClient(HttpClient http, string apiKey, TimeSpan? retryDelay = null) : ILlmClient
{
    private const int MaxAttempts = 3;
    // Relative to the HttpClient's BaseAddress, which the composition root sets from LlmBaseUrl.
    private const string ChatPath = "chat/completions";
    private readonly TimeSpan _retryDelay = retryDelay ?? TimeSpan.FromSeconds(2);

    public async Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("GROQ_API_KEY is not set");

        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
            ["temperature"] = 0,
            // The schema check and retry are ours (SummaryGenerator); JSON mode asks the model for JSON only.
            ["response_format"] = new JsonObject { ["type"] = "json_object" },
        };

        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, ChatPath) { Content = JsonContent.Create(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await SendOrFailAsync(request, ct);

            if (response.IsSuccessStatusCode)
            {
                var payload = await response.Content.ReadFromJsonAsync<JsonObject>(ct)
                    ?? throw new InvalidOperationException("empty response from the model service");
                return payload["choices"]!.AsArray()[0]!["message"]!["content"]!.GetValue<string>();
            }

            // NFR-03: rate limits and server errors are retried with exponential backoff, at most three attempts.
            var retryable = response.StatusCode == (HttpStatusCode)429 || (int)response.StatusCode >= 500;
            if (!retryable || attempt >= MaxAttempts)
                throw new HttpRequestException($"model service returned {(int)response.StatusCode}", null, response.StatusCode);

            await Task.Delay(TimeSpan.FromTicks(_retryDelay.Ticks * (1L << (attempt - 1))), ct);
        }
    }

    // The client's own timeout is a failure of this item, not a cancellation of the job (reviewer finding 3).
    private async Task<HttpResponseMessage> SendOrFailAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("the model call timed out");
        }
    }
}
