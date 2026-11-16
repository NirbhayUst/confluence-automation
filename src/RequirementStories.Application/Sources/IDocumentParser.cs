namespace RequirementStories.Application.Sources;

// FR-PRS-01: a parser turns one file's bytes into a title and sections.
public interface IDocumentParser
{
    bool CanParse(string extension);
    Task<ParsedDocument> ParseAsync(Stream stream, CancellationToken ct);
}

// FR-PRS-02, FR-PRS-04: sections keep headings; ImagesOmitted counts images that were skipped.
public sealed record ParsedDocument(string? Title, IReadOnlyList<Section> Sections, int ImagesOmitted);
