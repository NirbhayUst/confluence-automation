using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Publishing;
using RequirementStories.Domain;

namespace RequirementStories.Infrastructure;

// FR-MD-01..04, FR-TRC-01: byte-identical output for the same input. Front matter follows SPEC 7.2 (no job_id, no published_at).
public sealed class MarkdownRenderer : IMarkdownRenderer
{
    private const int MaxSlugLength = 60;

    public RenderedFile Render(StorySet set, PublicationContext context)
    {
        var shortHash = SourceIds.ShortHash(context.SourceId);
        var sb = new StringBuilder();

        sb.Append("---\n");
        sb.Append($"id: REQ-{shortHash}\n");
        sb.Append($"title: {Quote(context.SourceTitle)}\n");
        sb.Append($"source_type: {context.SourceType}\n");
        sb.Append($"source_id: {Quote(context.SourceId)}\n");
        sb.Append($"source_location: {Quote(context.SourceLocation)}\n");
        sb.Append($"source_hash: {Quote(context.SourceHash)}\n");
        sb.Append($"area: {Quote(Slug(context.Area))}\n");
        sb.Append($"template_version: {Quote(set.TemplateVersion)}\n");
        sb.Append($"generated_by: {Quote(set.Model)}\n");
        sb.Append("status: published\n");
        sb.Append("---\n\n");

        sb.Append($"# {context.SourceTitle}\n\n");
        sb.Append($"> Source: `{context.SourceLocation}` · Hash: `{Truncate(context.SourceHash, 8)}`\n\n");

        sb.Append("## Summary\n\n");
        sb.Append(set.Summary).Append("\n\n");

        if (set.Stories.Count == 0)
        {
            // FR-GEN-10, SPEC 7.5: the summary layout, used when a set carries no stories (v0.9, A24).
            sb.Append("## Key Points\n\n");
            AppendBullets(sb, set.KeyPoints ?? []);
            sb.Append("\n## Open Questions\n\n");
            AppendBullets(sb, set.OpenQuestions ?? []);
            return Finish(sb, context, shortHash);
        }

        sb.Append("## User Stories\n\n");
        for (var i = 0; i < set.Stories.Count; i++)
        {
            var story = set.Stories[i];
            sb.Append($"### {story.Id}: {story.Title}\n\n");
            sb.Append($"**As a** {story.Role}, **I want** {story.Capability}, **so that** {story.Benefit}.\n\n");
            sb.Append($"**Priority:** {story.Priority}\n");
            sb.Append($"**Source references:** {Join(story.SourceReferences)}\n\n");
            sb.Append("**Acceptance Criteria**\n\n");
            foreach (var ac in story.AcceptanceCriteria)
                sb.Append($"- [ ] {ac}\n");
            sb.Append("\n**Assumptions**\n\n");
            AppendBullets(sb, story.Assumptions);
            sb.Append("\n**Open Questions**\n\n");
            AppendBullets(sb, story.OpenQuestions);
            sb.Append('\n');
            if (i < set.Stories.Count - 1)
                sb.Append("---\n\n");
        }

        sb.Append("## Traceability\n\n");
        sb.Append("| Story ID | Source section | Priority |\n");
        sb.Append("|---|---|---|\n");
        foreach (var story in set.Stories)
            sb.Append($"| {story.Id} | {Join(story.SourceReferences)} | {story.Priority} |\n");

        return Finish(sb, context, shortHash);
    }

    private static RenderedFile Finish(StringBuilder sb, PublicationContext context, string shortHash)
    {
        var content = sb.ToString();
        var path = $"userstories/{Slug(context.Area)}/{Slug(context.SourceTitle)}--{shortHash}.md";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();
        return new RenderedFile(path, content, hash);
    }

    // FR-MD-02: a YAML double-quoted scalar. Backslashes and quotes are escaped so Windows paths and titles stay valid.
    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static void AppendBullets(StringBuilder sb, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            sb.Append("- None\n");
            return;
        }
        foreach (var item in items)
            sb.Append($"- {item}\n");
    }

    private static string Join(IReadOnlyList<string> items) =>
        items.Count == 0 ? "-" : string.Join(", ", items);

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length];

    // SPEC 7.3: lowercase ASCII, non-alphanumerics become '-', at most 60 characters.
    public static string Slug(string value)
    {
        var slug = Regex.Replace(value.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > MaxSlugLength)
            slug = slug[..MaxSlugLength].TrimEnd('-');
        // Reviewer finding 10: a title with no ASCII letters or digits still needs a readable name.
        return slug.Length == 0 ? "untitled" : slug;
    }
}
