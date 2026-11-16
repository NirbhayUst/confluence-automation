using System.Text.RegularExpressions;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.Application.Generation;

// FR-GEN-01..04: offline story generation with no LLM and no network. Each section that states a requirement
// (shall, must, should) becomes one story. The source's own words are used; anything the rules cannot find
// becomes an open question, never a made-up requirement. The output is deterministic.
public sealed class RuleBasedStoryGenerator : IStoryGenerator
{
    public const string ModelName = "rule-based-1";

    private static readonly Regex Statement = new(@"\b(shall|must|should)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex MustStatement = new(@"\b(shall|must)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AsA = new(@"\bAs an? (?<role>[^,.]+?),", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Leading = new(@"^(The\s+)?(system|application|solution)\s+(shall|must|should)\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Bullet = new(@"^([-*•]|\d+[.)])\s+", RegexOptions.CultureInvariant);

    public Task<GenerationOutcome> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct)
    {
        var stories = new List<UserStory>();
        var skipped = new List<string>();

        foreach (var section in item.Sections)
        {
            ct.ThrowIfCancellationRequested();
            var statements = Sentences(section.Text).Where(s => Statement.IsMatch(s)).ToList();
            if (statements.Count == 0)
            {
                skipped.Add(string.IsNullOrWhiteSpace(section.Heading) ? "(untitled section)" : section.Heading);
                continue;
            }
            stories.Add(BuildStory(section, statements, stories.Count + 1, SourceShort(item)));
        }

        if (stories.Count == 0)
            return Task.FromResult(GenerationOutcome.Failure("no requirement statements (shall, must, should) found in the document"));

        var summary = $"Generated without an LLM from {stories.Count} requirement section(s).";
        if (skipped.Count > 0)
            summary += " Sections with no requirement statements were not turned into stories: " + string.Join(", ", skipped) + ".";

        var set = new StorySet(item.SourceId, summary, stories, ModelName, options.TemplateVersion, options.Granularity);
        return Task.FromResult(GenerationOutcome.Success(set, fromCache: false));
    }

    private static UserStory BuildStory(Section section, IReadOnlyList<string> statements, int number, string shortId)
    {
        var openQuestions = new List<string>();
        var assumptions = new List<string>();

        var roleMatch = AsA.Match(section.Text);
        string role;
        if (roleMatch.Success)
        {
            role = roleMatch.Groups["role"].Value.Trim();
        }
        else
        {
            role = "user";
            assumptions.Add("Role defaulted to 'user'; the source does not name one.");
            openQuestions.Add("Who is the user role for this requirement?");
        }

        var first = statements[0];
        var capability = Leading.Replace(first, string.Empty).TrimEnd('.', '!', '?').Trim();
        assumptions.Add("Benefit is not stated in the source; the default is that the requirement is met.");

        var criteria = statements
            .Select(s => $"Given the requirement \"{section.Heading}\" applies, when it is exercised, then {Clean(s)}")
            .ToList();

        var priority = MustStatement.IsMatch(string.Join(" ", statements)) ? Priority.Must : Priority.Should;

        return new UserStory(
            Id: $"US-{shortId}-{number:D2}",
            Title: string.IsNullOrWhiteSpace(section.Heading) ? "Requirement" : section.Heading,
            Role: role,
            Capability: capability,
            Benefit: $"the requirement \"{section.Heading}\" is met",
            Priority: priority,
            AcceptanceCriteria: criteria,
            Assumptions: assumptions,
            OpenQuestions: openQuestions,
            SourceReferences: [section.Heading]);
    }

    // Splits text into sentences, one per line or per sentence end, and drops list markers.
    private static IEnumerable<string> Sentences(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var clean = Bullet.Replace(line.Trim(), string.Empty);
            if (clean.Length == 0)
                continue;
            foreach (var part in Regex.Split(clean, @"(?<=[.!?])\s+"))
            {
                var sentence = part.Trim();
                if (sentence.Length > 0)
                    yield return sentence;
            }
        }
    }

    private static string Clean(string sentence) => sentence.TrimEnd('.', '!', '?').Trim();

    private static string SourceShort(SourceItem item) => SourceIds.ShortHash(item.SourceId);
}
