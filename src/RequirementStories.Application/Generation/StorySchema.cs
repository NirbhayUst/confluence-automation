using System.Text.Json;
using Json.Schema;

namespace RequirementStories.Application.Generation;

// FR-GEN-02, FR-GEN-03: the generator output contract. Anything that does not match is rejected before rendering.
public sealed record StorySchemaResult(bool IsValid, IReadOnlyList<string> Errors);

public static class StorySchema
{
    private const string Json = """
        {
          "type": "object",
          "required": ["summary", "stories"],
          "properties": {
            "summary": { "type": "string", "minLength": 1 },
            "stories": {
              "type": "array",
              "minItems": 1,
              "items": {
                "type": "object",
                "required": ["title", "role", "capability", "benefit", "priority", "acceptanceCriteria", "assumptions", "openQuestions", "sourceReferences"],
                "properties": {
                  "title": { "type": "string", "minLength": 1 },
                  "role": { "type": "string", "minLength": 1 },
                  "capability": { "type": "string", "minLength": 1 },
                  "benefit": { "type": "string", "minLength": 1 },
                  "priority": { "enum": ["Must", "Should", "Could"] },
                  "acceptanceCriteria": { "type": "array", "minItems": 1, "items": { "type": "string", "minLength": 1 } },
                  "assumptions": { "type": "array", "items": { "type": "string" } },
                  "openQuestions": { "type": "array", "items": { "type": "string" } },
                  "sourceReferences": { "type": "array", "items": { "type": "string" } }
                }
              }
            }
          }
        }
        """;

    private static readonly JsonSchema Schema = JsonSchema.FromText(Json);

    public static StorySchemaResult Validate(string raw)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(raw);
        }
        catch (JsonException)
        {
            return new StorySchemaResult(false, ["output is not valid JSON"]);
        }

        using var _ = document;
        var result = Schema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (result.IsValid)
            return new StorySchemaResult(true, []);

        var errors = new List<string>();
        CollectErrors(result, errors);
        return new StorySchemaResult(false, errors.Count > 0 ? errors : ["output does not match the schema"]);
    }

    private static void CollectErrors(EvaluationResults result, List<string> errors)
    {
        if (result.Errors is not null)
            foreach (var message in result.Errors.Values)
                errors.Add($"{result.InstanceLocation}: {message}");
        if (result.Details is not null)
            foreach (var detail in result.Details)
                CollectErrors(detail, errors);
    }
}
