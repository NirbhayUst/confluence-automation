using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace RequirementStories.IntegrationTests.Fixtures;

// Synthetic documents built in code. No real customer data (SPEC section 13).
public static class SyntheticDocuments
{
    public static byte[] Docx(params (string style, string text)[] paragraphs)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body());
            foreach (var (style, text) in paragraphs)
            {
                var p = new Paragraph();
                if (!string.IsNullOrEmpty(style))
                    p.ParagraphProperties = new ParagraphProperties(new ParagraphStyleId { Val = style });
                p.Append(new Run(new Text(text)));
                main.Document.Body!.Append(p);
            }
            main.Document.Save();
        }
        return ms.ToArray();
    }

    // Minimal one-page PDF with Helvetica text. Offsets are computed, so the xref is valid.
    public static byte[] Pdf(string text)
    {
        var stream = $"BT /F1 24 Tf 72 720 Td ({text}) Tj ET";
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };

        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var off in offsets)
            sb.Append($"{off:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
