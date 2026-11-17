using System.Text;
using RequirementStories.Application.Sources;

namespace RequirementStories.Parsing;

// FR-PRS-02: plain text has no structure, so the whole file is one section.
public sealed class TxtParser : IDocumentParser
{
    public bool CanParse(string extension) => extension.Equals(".txt", StringComparison.OrdinalIgnoreCase);

    public async Task<ParsedDocument> ParseAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = (await reader.ReadToEndAsync(ct)).Trim();
        var sections = content.Length == 0
            ? new List<Section>()
            : new List<Section> { new(string.Empty, content) };
        return new ParsedDocument(null, sections, 0);
    }
}
