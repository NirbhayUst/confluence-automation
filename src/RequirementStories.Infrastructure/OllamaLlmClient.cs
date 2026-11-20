using System.Net.Http.Json;
using System.Text.Json.Nodes;
using RequirementStories.Application.Generation;

namespace RequirementStories.Infrastructure;

// FR-GEN-08: a free, local LLM through Ollama's chat API. One attempt, no retry: local calls fail fast.
// FR-SEC-03: the text is sent only to the configured base URL. The schema forces the output shape.
public sealed class OllamaLlmClient(HttpClient http, string formatSchemaJson) : ILlmClient
{
    public async Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
            ["stream"] = false,
            ["format"] = JsonNode.Parse(formatSchemaJson),
            ["options"] = new JsonObject { ["temperature"] = 0 },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = JsonContent.Create(body) };
        using var response = await SendOrFailAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"local model service returned {(int)response.StatusCode}", null, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<JsonObject>(ct)
            ?? throw new InvalidOperationException("empty response from the local model service");
        return payload["message"]!["content"]!.GetValue<string>();
    }

    // Reviewer finding 3: the client's own timeout is a failure of this item, not a cancellation of the job.
    private async Task<HttpResponseMessage> SendOrFailAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("the local model call timed out");
        }
    }
}
