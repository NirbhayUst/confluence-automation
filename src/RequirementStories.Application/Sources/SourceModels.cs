namespace RequirementStories.Application.Sources;

// A normalized document: the text the LLM reads, plus its hash and sections.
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
    string? RawContent = null);

// A heading and the text beneath it.
public sealed record Section(string Heading, string Text);

// An invalid input (for example a URL outside the allow-list) is a validation error, not a crash.
public sealed class SourceValidationException(string message) : Exception(message);
