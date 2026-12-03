namespace RequirementStories.Application.Generation;

// The fourteen sections of a detailed requirements document, in the order the business analysts use them.
// A generated document is saved only when every heading is present, as a "## " line, in this order.
public static class RequirementDocTemplate
{
    public static IReadOnlyList<string> Headings { get; } =
    [
        "Scope",
        "Stakeholders",
        "Business Rules",
        "Functional Requirements",
        "Validation Rules",
        "Assumptions",
        "Constraints",
        "Dependencies",
        "Exceptions",
        "Out of Scope",
        "Acceptance Criteria",
        "Non-Functional Requirements (NFRs)",
        "Success Metrics",
        "Open Questions",
    ];

    // Returns the problems found. An empty list means the document has all headings, in order.
    public static IReadOnlyList<string> Validate(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.TrimEnd())
            .ToList();

        var errors = new List<string>();
        var position = 0;
        foreach (var heading in Headings)
        {
            var index = lines.FindIndex(position, l => HeadingText(l) is { } text
                && string.Equals(text, heading, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                errors.Add($"missing or out-of-order section: {heading}");
                continue;
            }
            position = index + 1;
        }
        return errors;
    }

    // "## 3. Business Rules" and "## Business Rules" both give "Business Rules". Anything else gives null.
    private static string? HeadingText(string line)
    {
        if (!line.StartsWith("## ", StringComparison.Ordinal))
            return null;
        var text = line[3..].Trim();
        var dot = text.IndexOf(". ", StringComparison.Ordinal);
        if (dot > 0 && text[..dot].All(char.IsDigit))
            text = text[(dot + 2)..].Trim();
        return text;
    }
}
