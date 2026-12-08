namespace RequirementStories.Application.Spec;

// The one-spec layout both spec runs must follow. prompts/setup.md lists the same headings; keep them in step.
// A spec is saved only when it has a level-1 title and every heading below, as a level-2 heading, in this order.
public static class SpecValidator
{
    public static IReadOnlyList<string> RequiredHeadings { get; } =
    [
        "Overview",
        "User Scenarios",
        "Requirements",
        "Non-Functional Requirements",
        "Assumptions",
        "Open Questions",
        "Success Criteria",
    ];

    // Returns the problems found. An empty list means the spec passes.
    public static IReadOnlyList<string> Validate(string markdown)
    {
        var problems = new List<string>();
        var lines = markdown.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).ToList();

        if (!lines.Any(l => l.StartsWith("# ", StringComparison.Ordinal)))
            problems.Add("missing the level-1 title");

        var position = 0;
        foreach (var heading in RequiredHeadings)
        {
            var found = false;
            var searchStart = position;
            for (; position < lines.Count; position++)
            {
                var line = lines[position];
                if (line.StartsWith("## ", StringComparison.Ordinal)
                    && line.Contains(heading, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    position++;
                    break;
                }
            }
            if (!found)
            {
                // Keep the search position so one missing heading does not hide the ones after it.
                position = searchStart;
                problems.Add($"missing heading in order: {heading}");
            }
        }
        return problems;
    }
}
