using System.Text.Json;
using Json.Schema;

namespace RequirementStories.Application.Generation;

// FR-GEN-10, A24: the summary output contract. Story fields are rejected; v0.9 produces summaries only.
public static class SummarySchema
{
    public const string SchemaText = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["summary", "keyPoints", "openQuestions"],
          "properties": {
            "summary": { "type": "string", "minLength": 1 },
            "keyPoints": { "type": "array", "items": { "type": "string" } },
            "openQuestions": { "type": "array", "items": { "type": "string" } }
          }
        }
        """;

    private static readonly JsonSchema Schema = JsonSchema.FromText(SchemaText);

    // FR-GEN-03: same shape as StorySchema.Validate. Ruling (Task 3): one short error message; the
    // validator's detail is not reused because CollectErrors in StorySchema is private and stays untouched.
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
        return result.IsValid
            ? new StorySchemaResult(true, [])
            : new StorySchemaResult(false, ["output does not match the summary schema"]);
    }
}
