using System.Text.Json.Nodes;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.Application.Generation;

// FR-GEN-01, FR-GEN-03, FR-GEN-07, FR-GEN-10: summarise, validate, retry once with the errors, then fail the item.
// The shape matches StoryGenerator, but the output carries key points and open questions and no stories (A24).
public sealed class SummaryGenerator(ILlmClient llm, IStorySetCache cache) : IStoryGenerator
{
    private const int MaxAttempts = 2;
    private const int MaxTextCharacters = 60_000;

    public async Task<GenerationOutcome> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct)
    {
        var key = StoryCacheKey.From(item, options);
        if (!options.ForceRegenerate && cache.TryGet(key, out var cached) && cached is not null)
            return GenerationOutcome.Success(cached, fromCache: true);

        // A25 (accepted by the owner): text over the limit fails with a reason; chunked summaries are deferred.
        if ((item.RawContent ?? item.PlainText).Length > MaxTextCharacters)
            return GenerationOutcome.Failure("the page text is over 60,000 characters; chunked summaries are not in v0.9");

        var prompt = SummaryPrompt.Build(item, options);
        string? lastErrors = null;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var attemptPrompt = lastErrors is null
                ? prompt
                : prompt + "\n\nYour previous answer failed validation with these errors. Return corrected JSON only:\n" + lastErrors;

            var raw = await llm.CompleteAsync(attemptPrompt, options.Model, ct);
            var check = SummarySchema.Validate(raw);
            if (check.IsValid)
            {
                var set = Map(raw, item, options);
                cache.Set(key, set);
                return GenerationOutcome.Success(set, fromCache: false);
            }
            lastErrors = string.Join("\n", check.Errors);
        }

        return GenerationOutcome.Failure("output failed schema validation after one retry");
    }

    private static StorySet Map(string raw, SourceItem item, GenerationOptions options)
    {
        var root = JsonNode.Parse(raw)!.AsObject();
        return new StorySet(
            item.SourceId,
            root["summary"]!.GetValue<string>(),
            [],
            options.Model,
            options.TemplateVersion,
            options.Granularity,
            Strings(root["keyPoints"]),
            Strings(root["openQuestions"]));
    }

    private static IReadOnlyList<string> Strings(JsonNode? node) =>
        node is JsonArray array ? array.Select(n => n!.GetValue<string>()).ToList() : [];
}
