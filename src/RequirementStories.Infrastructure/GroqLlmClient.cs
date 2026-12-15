using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using RequirementStories.Application.Generation;

namespace RequirementStories.Infrastructure;

// FR-GEN-08, FR-SEC-03, FR-CFG-02, A3: Groq's OpenAI-compatible chat API. Owner decision 2026-11-20: Groq replaces the
// local Ollama model. Page text leaves the company network, so compliance confirmation is open (A20).
// The key is sent only in the bearer header. It is never logged, and it never appears in an error message.
public sealed class GroqLlmClient(
    HttpClient http, string apiKey, TimeSpan? retryDelay = null, Func<TimeSpan, CancellationToken, Task>? delay = null) : ILlmClient
{
    // Groq's limit is per minute (tokens per minute), so a retry has to wait for the window to move on. On a 429 the
    // wait is the one Groq names (retry-after, else x-ratelimit-reset-tokens), which is usually a few seconds. Without
    // either header the waits double: 20s, 40s, 80s, 160s.
    private const int MaxAttempts = 5;
    // A server-named wait longer than this is treated as a sign of a daily limit, and capped so the job does not hang.
    private static readonly TimeSpan MaxServerDelay = TimeSpan.FromMinutes(3);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    // Output cap per call. With the 5,000-character document budget, input plus this cap stays under the 8,000-token
    // minute limit on the current tier.
    private const int MaxOutputTokens = 3000;
    // Relative to the HttpClient's BaseAddress, which the composition root sets from LlmBaseUrl.
    private const string ChatPath = "chat/completions";
    private readonly TimeSpan _retryDelay = retryDelay ?? TimeSpan.FromSeconds(20);

    // Pacing for parallel calls. Groq admits a request only when the prompt plus max_completion_tokens fits in the tokens
    // left this minute, and the allowance refills evenly over the minute. The client is a singleton, so this state is
    // shared by every call in flight: each call waits here until its estimated size fits, then reserves it. Parallel
    // batches therefore queue for the allowance instead of colliding on 429 and using up their retries. The state comes
    // from Groq's own x-ratelimit headers; until the first response it is unknown and calls go straight through.
    // A 429 is still handled below, because the estimate is approximate.
    private readonly SemaphoreSlim _paceGate = new(1, 1);
    private readonly Lock _state = new();
    private long _limitTokens;        // x-ratelimit-limit-tokens; 0 = not seen yet
    private double _remainingTokens;  // tokens left at _observedAt
    private DateTimeOffset _observedAt;

    // About three characters per token for dense page text, the same figure the batch budget uses.
    public static int EstimateTokens(string prompt) => prompt.Length / 3 + MaxOutputTokens;

    public async Task<string> CompleteAsync(string prompt, string model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("GROQ_API_KEY is not set");

        await ReserveAsync(EstimateTokens(prompt), ct);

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
            Observe(response);

            if (response.IsSuccessStatusCode)
            {
                var payload = await response.Content.ReadFromJsonAsync<JsonObject>(ct)
                    ?? throw new InvalidOperationException("empty response from the model service");
                return payload["choices"]!.AsArray()[0]!["message"]!["content"]!.GetValue<string>();
            }

            // NFR-03: rate limits and server errors are retried, at most MaxAttempts attempts in all.
            var rateLimited = response.StatusCode == (HttpStatusCode)429;
            var retryable = rateLimited || (int)response.StatusCode >= 500;
            if (!retryable || attempt >= MaxAttempts)
                throw new HttpRequestException($"model service returned {(int)response.StatusCode}", null, response.StatusCode);

            var backoff = TimeSpan.FromTicks(_retryDelay.Ticks * (1L << (attempt - 1)));
            var serverDelay = rateLimited ? ServerNamedDelay(response) : null;
            await _delay(serverDelay is { } named ? Min(named, MaxServerDelay) : backoff, ct);
        }
    }

    // Waits until the estimated request fits in the tokens left this minute, then takes them. Callers are served one at
    // a time, so two parallel calls cannot both count the same tokens.
    private async Task ReserveAsync(int estimate, CancellationToken ct)
    {
        // The gate queues the callers; the lock only guards the counters, so a response is never held up by a waiting call.
        await _paceGate.WaitAsync(ct);
        try
        {
            TimeSpan wait;
            lock (_state)
            {
                if (_limitTokens <= 0)
                    return;
                wait = TakeOrWait(estimate);
            }
            if (wait <= TimeSpan.Zero)
                return;

            await _delay(Min(wait, TimeSpan.FromMinutes(1)), ct);
            lock (_state)
            {
                // After the wait the allowance has refilled by at least the missing part, so the call goes ahead.
                var needed = Math.Min(estimate, _limitTokens);
                _remainingTokens = Math.Max(0, Available(DateTimeOffset.UtcNow) - needed);
                _observedAt = DateTimeOffset.UtcNow;
            }
        }
        finally
        {
            _paceGate.Release();
        }
    }

    // Takes the tokens and returns zero when they fit; otherwise takes nothing and returns how long the refill takes.
    // Called under the state lock.
    private TimeSpan TakeOrWait(int estimate)
    {
        var now = DateTimeOffset.UtcNow;
        var available = Available(now);
        // A request larger than the whole allowance can only wait for a full refill; Groq decides the rest.
        var needed = Math.Min(estimate, _limitTokens);
        if (available >= needed)
        {
            _remainingTokens = available - needed;
            _observedAt = now;
            return TimeSpan.Zero;
        }
        return TimeSpan.FromSeconds((needed - available) / (_limitTokens / 60.0));
    }

    // Tokens left now: the last known figure plus the even refill since then, never above the limit.
    private double Available(DateTimeOffset now) =>
        Math.Min(_limitTokens, _remainingTokens + Math.Max(0, (now - _observedAt).TotalSeconds) * (_limitTokens / 60.0));

    // Takes the allowance Groq reports on any response. Responses without the headers change nothing.
    private void Observe(HttpResponseMessage response)
    {
        if (!TryHeaderNumber(response, "x-ratelimit-limit-tokens", out var limit) || limit <= 0
            || !TryHeaderNumber(response, "x-ratelimit-remaining-tokens", out var remaining))
            return;
        lock (_state)
        {
            _limitTokens = (long)limit;
            _remainingTokens = Math.Clamp(remaining, 0, limit);
            _observedAt = DateTimeOffset.UtcNow;
        }
    }

    private static bool TryHeaderNumber(HttpResponseMessage response, string name, out double value)
    {
        value = 0;
        return response.Headers.TryGetValues(name, out var values)
            && double.TryParse(values.FirstOrDefault(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    // The wait the server asks for on a 429: retry-after (seconds or a date), else x-ratelimit-reset-tokens
    // (a duration such as "7.66s", "1m2.5s" or "450ms"). Null when neither header is usable.
    public static TimeSpan? ServerNamedDelay(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
            return delta;
        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
        if (response.Headers.TryGetValues("x-ratelimit-reset-tokens", out var values)
            && TryParseDuration(values.FirstOrDefault(), out var reset))
            return reset;
        return null;
    }

    // Parses durations in the form Groq uses: optional hours, minutes, seconds and milliseconds, e.g. "1m2.5s", "450ms".
    public static bool TryParseDuration(string? text, out TimeSpan value)
    {
        value = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var match = System.Text.RegularExpressions.Regex.Match(text.Trim(),
            @"^(?:(?<h>\d+(?:\.\d+)?)h)?(?:(?<m>\d+(?:\.\d+)?)m(?!s))?(?:(?<s>\d+(?:\.\d+)?)s)?(?:(?<ms>\d+(?:\.\d+)?)ms)?$");
        if (!match.Success || match.Length == 0)
            return false;
        double Part(string name) => match.Groups[name].Success
            ? double.Parse(match.Groups[name].Value, System.Globalization.CultureInfo.InvariantCulture)
            : 0;
        value = TimeSpan.FromHours(Part("h")) + TimeSpan.FromMinutes(Part("m"))
              + TimeSpan.FromSeconds(Part("s")) + TimeSpan.FromMilliseconds(Part("ms"));
        return true;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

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
