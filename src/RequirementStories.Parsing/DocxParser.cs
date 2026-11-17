using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using RequirementStories.Application.Sources;

namespace RequirementStories.Parsing;

// FR-PRS-02: Heading1..Heading6 styles become section headings. Tables become pipe-separated rows.
// Macros and embedded content are never executed (SPEC section 12, item 5).
public sealed class DocxParser : IDocumentParser
{
    private static readonly Regex HeadingStyle = new(@"^Heading([1-6])$", RegexOptions.CultureInvariant);

    public bool CanParse(string extension) => extension.Equals(".docx", StringComparison.OrdinalIgnoreCase);

    public Task<ParsedDocument> ParseAsync(Stream stream, CancellationToken ct)
    {
        using var doc = WordprocessingDocument.Open(stream, isEditable: false);
        var body = doc.MainDocumentPart?.Document?.Body
            ?? throw new DocumentParseException("document has no body");

        var sections = new List<Section>();
        string? title = null;
        var heading = string.Empty;
        var text = new StringBuilder();

        void Flush()
        {
            if (heading.Length > 0 || text.Length > 0)
                sections.Add(new Section(heading, text.ToString().Trim()));
            text.Clear();
        }

        foreach (var child in body.ChildElements)
        {
            ct.ThrowIfCancellationRequested();
            if (child is Paragraph paragraph)
            {
                var style = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
                var isHeading = style is not null && HeadingStyle.IsMatch(style);
                var paragraphText = paragraph.InnerText.Trim();
                if (isHeading)
                {
                    Flush();
                    heading = paragraphText;
                    title ??= paragraphText;
                }
                else if (paragraphText.Length > 0)
                {
                    text.AppendLine(paragraphText);
                }
            }
            else if (child is Table table)
            {
                foreach (var row in table.Elements<TableRow>())
                {
                    var cells = row.Elements<TableCell>().Select(c => c.InnerText.Trim());
                    text.AppendLine(string.Join(" | ", cells));
                }
            }
        }
        Flush();

        // FR-PRS-04: images are not extracted; the count is recorded.
        var images = body.Descendants<Drawing>().Count();
        return Task.FromResult(new ParsedDocument(title, sections, images));
    }
}
