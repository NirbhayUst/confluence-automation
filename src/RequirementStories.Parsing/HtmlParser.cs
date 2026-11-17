using System.Text;
using RequirementStories.Application.Sources;

namespace RequirementStories.Parsing;

// FR-PRS-02: h1..h6 start sections; paragraphs, list items, table rows and preformatted text become their text.
// Parsed with AngleSharp, which never runs scripts.
public sealed class HtmlParser : IDocumentParser
{
    private const string Selector = "h1,h2,h3,h4,h5,h6,p,li,tr,pre";

    public bool CanParse(string extension) =>
        extension.Equals(".html", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".htm", StringComparison.OrdinalIgnoreCase);

    public async Task<ParsedDocument> ParseAsync(Stream stream, CancellationToken ct)
    {
        var parser = new AngleSharp.Html.Parser.HtmlParser();
        var doc = await parser.ParseDocumentAsync(stream, ct);
        var body = doc.Body ?? throw new DocumentParseException("document has no body");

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

        foreach (var element in body.QuerySelectorAll(Selector))
        {
            ct.ThrowIfCancellationRequested();
            var tag = element.LocalName;
            if (tag.Length == 2 && tag[0] == 'h')
            {
                Flush();
                heading = element.TextContent.Trim();
                title ??= heading;
            }
            else if (tag == "tr")
            {
                var cells = element.Children
                    .Where(c => c.LocalName is "td" or "th")
                    .Select(c => c.TextContent.Trim());
                text.AppendLine(string.Join(" | ", cells));
            }
            else
            {
                var content = element.TextContent.Trim();
                if (content.Length > 0)
                    text.AppendLine(content);
            }
        }
        Flush();

        var images = body.QuerySelectorAll("img").Length;
        return new ParsedDocument(title ?? doc.Title, sections, images);
    }
}
