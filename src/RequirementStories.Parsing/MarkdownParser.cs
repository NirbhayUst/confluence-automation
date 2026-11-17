using System.Text;
using System.Text.RegularExpressions;
using RequirementStories.Application.Sources;

namespace RequirementStories.Parsing;

// FR-PRS-02, FR-PRS-04: '#' headings start sections; image syntax is removed and counted.
public sealed class MarkdownParser : IDocumentParser
{
    private static readonly Regex Heading = new(@"^(#{1,6})\s+(.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Image = new(@"!\[[^\]]*\]\([^)]*\)", RegexOptions.CultureInvariant);

    public bool CanParse(string extension) => extension.Equals(".md", StringComparison.OrdinalIgnoreCase);

    public async Task<ParsedDocument> ParseAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = (await reader.ReadToEndAsync(ct)).Replace("\r\n", "\n");

        var images = Image.Matches(content).Count;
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

        foreach (var line in content.Split('\n'))
        {
            var match = Heading.Match(line);
            if (match.Success)
            {
                Flush();
                heading = match.Groups[2].Value.Trim();
                title ??= heading;
            }
            else
            {
                text.AppendLine(Image.Replace(line, string.Empty).TrimEnd());
            }
        }
        Flush();

        return new ParsedDocument(title, sections, images);
    }
}
