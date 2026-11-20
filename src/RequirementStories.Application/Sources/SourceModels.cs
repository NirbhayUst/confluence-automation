namespace RequirementStories.Application.Sources;

// FR-SRC-02: one row per file found in a registered source.
public sealed record SourceDescriptor(
    string SourceId,
    string RelativePath,
    long SizeBytes,
    DateTimeOffset LastModified,
    string Type,
    string? SkipReason);

// FR-SRC-01: a folder query. Recursive is on by default (FR-SRC-02).
public sealed record SourceQuery(string Root, bool Recursive = true);

// FR-PRS-01: normalized representation of one requirement document.
// Task 2 defines the shape; Task 3 fills it from parsers.
public sealed record SourceItem(
    string SourceId,
    string Title,
    string SourceType,
    string SourceLocation,
    string ContentHash,
    string PlainText,
    IReadOnlyList<Section> Sections,
    int ImagesOmitted,
    DateTimeOffset ExtractedAt,
    // A26: the text the summary reads (storage or Markdown) when the connector set it; null for local documents.
    string? RawContent = null);

// FR-PRS-02: a heading and the text beneath it.
public sealed record Section(string Heading, string Text);

// FR-SRC-01: an invalid or non-existent path is a validation error, not a crash.
public sealed class SourceValidationException(string message) : Exception(message);
