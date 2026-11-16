using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.Application.Generation;

// FR-GEN-01, FR-GEN-03, FR-GEN-07: generate, validate, retry once with the errors, then fail the item.
public sealed class StoryGenerator(ILlmClient llm, IStorySetCache cache) : IStoryGenerator
{
    private const int MaxAttempts = 2;

    public async Task<GenerationOutcome> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct)
    {
        var key = StoryCacheKey.From(item, options);
        if (!options.ForceRegenerate && cache.TryGet(key, out var cached) && cached is not null)
            return GenerationOutcome.Success(cached, fromCache: true);

        var prompt = StoryPrompt.Build(item, options);
        string? lastErrors = null;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var attemptPrompt = lastErrors is null
                ? prompt
                : prompt + "\n\nYour previous answer failed validation with these errors. Return corrected JSON only:\n" + lastErrors;

            var raw = await llm.CompleteAsync(attemptPrompt, options.Model, ct);
            var check = StorySchema.Validate(raw);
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
        var shortId = SourceIds.ShortHash(item.SourceId);
        var stories = root["stories"]!.AsArray()
            .Select((node, index) => MapStory(node!.AsObject(), shortId, index + 1))
            .ToList();

        return new StorySet(
            item.SourceId,
            root["summary"]!.GetValue<string>(),
            stories,
            options.Model,
            options.TemplateVersion,
            options.Granularity);
    }

    private static UserStory MapStory(JsonObject s, string shortId, int number) => new(
        Id: $"US-{shortId}-{number:D2}",
        Title: s["title"]!.GetValue<string>(),
        Role: s["role"]!.GetValue<string>(),
        Capability: s["capability"]!.GetValue<string>(),
        Benefit: s["benefit"]!.GetValue<string>(),
        Priority: Enum.Parse<Priority>(s["priority"]!.GetValue<string>()),
        AcceptanceCriteria: Strings(s["acceptanceCriteria"]),
        Assumptions: Strings(s["assumptions"]),
        OpenQuestions: Strings(s["openQuestions"]),
        SourceReferences: Strings(s["sourceReferences"]));

    private static IReadOnlyList<string> Strings(JsonNode? node) =>
        node is JsonArray array ? array.Select(n => n!.GetValue<string>()).ToList() : [];
}

// SPEC 7.3: shortHash is the first 8 characters of the SHA-256 of the source id, so renames keep the path.
public static class SourceIds
{
    public static string ShortHash(string sourceId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourceId)))[..8].ToLowerInvariant();
}
