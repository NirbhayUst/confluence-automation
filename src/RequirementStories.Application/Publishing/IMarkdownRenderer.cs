using RequirementStories.Domain;

namespace RequirementStories.Application.Publishing;

// FR-MD-01: one Markdown file per source item.
public interface IMarkdownRenderer
{
    RenderedFile Render(StorySet set, PublicationContext context);
}

// RelativePath is relative to the brain/ folder root, e.g. userstories/auth/login--4e1a4a3b.md (SPEC 7.3).
public sealed record RenderedFile(string RelativePath, string Content, string ContentHash);

// Facts about the source that the front matter and body need. Nothing here depends on the job (FR-MD-04).
public sealed record PublicationContext(
    string Area,
    string SourceTitle,
    string SourceType,
    string SourceId,
    string SourceLocation,
    string SourceHash);
