using System.Security.Cryptography;
using RequirementStories.Application.Sources;

namespace RequirementStories.Parsing;

// FR-PRS-05: a failed document raises DocumentParseException; the job runner records it and continues.
public sealed class DocumentParseException(string message) : Exception(message);

public sealed record ParsedFile(ParsedDocument Parsed, string ContentHash, long SizeBytes);

// FR-SRC-03, FR-PRS-01: routes a file to its parser and hashes its bytes (SHA-256).
public sealed class DocumentParserRegistry
{
    // Section 12, item 5: input size limit.
    public const long MaxFileBytes = 25L * 1024 * 1024;

    private readonly IReadOnlyList<IDocumentParser> _parsers =
    [
        new DocxParser(),
        new PdfParser(),
        new HtmlParser(),
        new MarkdownParser(),
        new TxtParser(),
    ];

    public async Task<ParsedFile> ParseFileAsync(string path, CancellationToken ct)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
            throw new DocumentParseException("file not found");
        if (info.Length > MaxFileBytes)
            throw new DocumentParseException("file exceeds the 25 MB limit");

        var parser = _parsers.FirstOrDefault(p => p.CanParse(info.Extension))
            ?? throw new DocumentParseException("unsupported file type");

        var bytes = await File.ReadAllBytesAsync(path, ct);
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var parsed = await parser.ParseAsync(stream, ct);
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new ParsedFile(parsed, hash, bytes.Length);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DocumentParseException)
        {
            // FR-SEC-01: the message never includes document content.
            throw new DocumentParseException("could not read the document");
        }
    }
}
