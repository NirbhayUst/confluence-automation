namespace RequirementStories.Application.Sources;

// The parse result of one document plus the SHA-256 of its bytes (FR-PRS-01).
public sealed record ParsedFile(ParsedDocument Parsed, string ContentHash, long SizeBytes);

// The parsing port. Infrastructure depends on this, never on the Parsing project (SPEC 8.6).
public interface IDocumentReader
{
    Task<ParsedFile> ReadFileAsync(string path, CancellationToken ct);
    Task<ParsedFile> ParseBytesAsync(byte[] bytes, string extension, CancellationToken ct);
}
