using System.Text;
using System.Text.RegularExpressions;

namespace RequirementStories.Application.Sources;

// FR-PRS-01, FR-PRS-03: builds a SourceItem from a parse result and splits it into budget-sized chunks.
public static class Normalizer
{
    public static SourceItem Build(
        string sourceId,
        string sourceLocation,
        string sourceType,
        string contentHash,
        ParsedDocument parsed,
        string fallbackTitle,
        DateTimeOffset extractedAt)
    {
        var title = string.IsNullOrWhiteSpace(parsed.Title) ? fallbackTitle : parsed.Title!;
        var plainText = string.Join("\n\n", parsed.Sections.Select(s =>
            string.IsNullOrEmpty(s.Heading) ? s.Text : $"{s.Heading}\n{s.Text}"));
        return new SourceItem(
            sourceId, title, sourceType, sourceLocation, contentHash,
            plainText, parsed.Sections, parsed.ImagesOmitted, extractedAt);
    }

    // FR-PRS-03: no chunk exceeds maxChars. Whole sections are packed first; a section that is
    // too large on its own is split at sentence ends, and only as a last resort mid-sentence.
    public static IReadOnlyList<string> Chunk(SourceItem item, int maxChars)
    {
        var chunks = new List<string>();
        var current = new StringBuilder();

        foreach (var piece in item.Sections.SelectMany(s => Pieces(s, maxChars)))
        {
            if (current.Length > 0 && current.Length + 2 + piece.Length > maxChars)
            {
                chunks.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0)
                current.Append("\n\n");
            current.Append(piece);
        }

        if (current.Length > 0)
            chunks.Add(current.ToString());
        return chunks;
    }

    private static IEnumerable<string> Pieces(Section section, int maxChars)
    {
        var heading = string.IsNullOrEmpty(section.Heading) ? string.Empty : section.Heading + "\n";
        var whole = heading + section.Text;
        if (whole.Length <= maxChars)
        {
            yield return whole;
            yield break;
        }

        var buffer = new StringBuilder(heading);
        foreach (var sentence in Regex.Split(section.Text, @"(?<=[.!?])\s+"))
        {
            foreach (var part in HardSplit(sentence, maxChars - 1))
            {
                var needsSpace = buffer.Length > 0 && buffer[^1] != '\n';
                if (buffer.Length > 0 && buffer.Length + (needsSpace ? 1 : 0) + part.Length > maxChars)
                {
                    yield return buffer.ToString().TrimEnd();
                    buffer.Clear();
                    needsSpace = false;
                }
                if (needsSpace)
                    buffer.Append(' ');
                buffer.Append(part);
            }
        }

        if (buffer.Length > 0)
            yield return buffer.ToString().TrimEnd();
    }

    private static IEnumerable<string> HardSplit(string text, int size)
    {
        for (var i = 0; i < text.Length; i += size)
            yield return text.Substring(i, Math.Min(size, text.Length - i));
    }
}
