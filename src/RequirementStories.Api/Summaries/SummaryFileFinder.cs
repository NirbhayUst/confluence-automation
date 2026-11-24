namespace RequirementStories.Api.Summaries;

public sealed record StoredSummary(
    string Title,
    string SourceLocation,
    string GeneratedBy,
    DateTimeOffset UpdatedAt,
    string Markdown);

// Finds the summary the pipeline wrote for one Confluence page, by the source_id in its front matter (SPEC 7.3).
// Only .md files directly inside the given folder are read, and the page id is compared as text, never used as a path.
// If more than one file names the page (the title changed), the newest one wins.
public static class SummaryFileFinder
{
    public static StoredSummary? Find(string folder, string pageId)
    {
        if (!Directory.Exists(folder))
            return null;

        StoredSummary? best = null;
        foreach (var path in Directory.EnumerateFiles(folder, "*.md", SearchOption.TopDirectoryOnly))
        {
            var candidate = Parse(File.ReadAllText(path), pageId, File.GetLastWriteTimeUtc(path));
            if (candidate is not null && (best is null || candidate.UpdatedAt > best.UpdatedAt))
                best = candidate;
        }
        return best;
    }

    internal static StoredSummary? Parse(string text, string pageId, DateTimeOffset updatedAt)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2 || lines[0] != "---")
            return null;
        var end = Array.IndexOf(lines, "---", 1);
        if (end < 0)
            return null;

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines[1..end])
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
                continue;
            fields[line[..colon].Trim()] = line[(colon + 1)..].Trim().Trim('"');
        }

        if (!fields.TryGetValue("source_id", out var sourceId) || sourceId != pageId)
            return null;

        var body = string.Join('\n', lines[(end + 1)..]).Trim();
        return new StoredSummary(
            fields.GetValueOrDefault("title", string.Empty),
            fields.GetValueOrDefault("source_location", string.Empty),
            fields.GetValueOrDefault("generated_by", string.Empty),
            updatedAt,
            body);
    }
}
