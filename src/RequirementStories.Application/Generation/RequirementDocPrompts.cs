using System.Text;

namespace RequirementStories.Application.Generation;

// The three generators. Each gets the same source text and template; only the method named in the prompt differs.
public static class RequirementDocPrompts
{
    public const string Superpowers = "superpowers";
    public const string SpecKit = "speckit";
    public const string Claude = "claude";

    public static IReadOnlyList<string> Generators { get; } = [Superpowers, SpecKit, Claude];

    public static string Build(string generator, string pageTitle, string sourceUrl, string sourceText)
    {
        var method = generator switch
        {
            Superpowers => "Use the superpowers:brainstorming skill on the source below. Explore the requirements, the open choices and the risks, then write the final document.",
            SpecKit => "Use the speckit-specify skill on the source below to draft the specification, then the speckit-clarify skill to resolve gaps. Then write the final document.",
            Claude => "Read the source below and write the final document directly.",
            _ => throw new ArgumentOutOfRangeException(nameof(generator), generator, "unknown generator"),
        };

        var headings = string.Join("\n", RequirementDocTemplate.Headings.Select((h, i) => $"## {i + 1}. {h}"));

        var sb = new StringBuilder();
        sb.AppendLine("You are writing a detailed requirements document for business analysts.");
        sb.AppendLine();
        sb.AppendLine(method);
        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("- You cannot ask questions. Make each decision yourself and record it under Assumptions or Open Questions.");
        sb.AppendLine("- Do not use any tools. Do not create or edit files. Answer with the document only.");
        sb.AppendLine("- Write user stories as \"As a <role>, I want <capability>, so that <benefit>\" with acceptance criteria.");
        sb.AppendLine("- Cite the source section for each requirement, for example [Source: Key requirements].");
        sb.AppendLine("- Anything the source does not state is marked [Assumption]. Anything it leaves undecided goes under Open Questions.");
        sb.AppendLine("- Restate the source as requirements. Do not copy it verbatim.");
        sb.AppendLine("- Start with a level-1 title and a short header naming the source title and URL.");
        sb.AppendLine("- Use these level-2 headings, in this order, and no others at that level:");
        sb.AppendLine(headings);
        sb.AppendLine();
        sb.AppendLine($"Source title: {pageTitle}");
        sb.AppendLine($"Source URL: {sourceUrl}");
        sb.AppendLine();
        sb.AppendLine("<source>");
        sb.AppendLine(sourceText);
        sb.AppendLine("</source>");
        return sb.ToString();
    }
}
