using RequirementStories.Application.Sources;
using UglyToad.PdfPig;

namespace RequirementStories.Parsing;

// FR-PRS-01, FR-PRS-04: PDF text by page. PDFs carry no reliable heading structure, so each page is a section.
// Scanned PDFs (no text layer) produce no sections; OCR is out of scope (A6).
public sealed class PdfParser : IDocumentParser
{
    public bool CanParse(string extension) => extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public Task<ParsedDocument> ParseAsync(Stream stream, CancellationToken ct)
    {
        using var pdf = PdfDocument.Open(stream);
        var sections = new List<Section>();
        var images = 0;
        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            var text = page.Text.Trim();
            if (text.Length > 0)
                sections.Add(new Section($"Page {page.Number}", text));
            images += page.GetImages().Count();
        }
        return Task.FromResult(new ParsedDocument(null, sections, images));
    }
}
