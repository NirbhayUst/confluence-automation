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
    // Groq's limit is per minute (tokens per minute), so a retry has to wait for the window to move on. The waits double:
    // 20s, 40s, 80s, 160s, about five minutes in total.
    private const int MaxAttempts = 5;
    // Output cap per call. With the 5,000-character document budget, input plus this cap stays under the 8,000-token
    // minute limit on the current tier.
    private const int MaxOutputTokens = 3000;
    // Relative to the HttpClient's BaseAddress, which the composition root sets from LlmBaseUrl.
    private const string ChatPath = "chat/completions";
    private readonly TimeSpan _retryDelay = retryDelay ?? TimeSpan.FromSeconds(20);

    public async Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("GROQ_API_KEY is not set");

        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
            ["temperature"] = 0,
            // Input and output count together against the tokens-per-minute limit, so the reply is capped. A reply
            // that hits the cap is cut off before design.md, which fails the format check.
            ["max_completion_tokens"] = MaxOutputTokens,
            // Low reasoning effort: the model reasons less before it writes the files. In a test the call dropped from
            // about 1,900 to about 900 output tokens and from over a minute to a few seconds, with the same format.
            ["reasoning_effort"] = "low",
            // No JSON mode: the consolidation reply is marked text (<<<FILE ...>>>), checked by ConsolidationOutput.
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
