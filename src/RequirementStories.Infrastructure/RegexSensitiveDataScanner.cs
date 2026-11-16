using System.Text.RegularExpressions;
using RequirementStories.Application.Security;

namespace RequirementStories.Infrastructure;

// FR-SEC-01: regex detectors for SSN, Aadhaar, PAN, passport, driving licence, card numbers and patient markers.
// Card numbers must also pass a Luhn check. Text is scanned in windows that overlap by 200 characters,
// so a match split across a chunk boundary is still found; overlapping hits are reported once.
public sealed class RegexSensitiveDataScanner : ISensitiveDataScanner
{
    private const int Overlap = 200;

    private static readonly (string Type, Regex Pattern)[] Detectors =
    [
        ("CreditCard", new Regex(@"(?<!\d)(?:\d[ -]?){12,18}\d(?!\d)", RegexOptions.CultureInvariant)),
        ("SSN", new Regex(@"(?<!\d)\d{3}-\d{2}-\d{4}(?!\d)", RegexOptions.CultureInvariant)),
        ("Aadhaar", new Regex(@"(?<!\d)[2-9]\d{3} \d{4} \d{4}(?!\d)", RegexOptions.CultureInvariant)),
        ("PAN", new Regex(@"\b[A-Z]{5}\d{4}[A-Z]\b", RegexOptions.CultureInvariant)),
        ("Passport", new Regex(@"\b[A-PR-WY][1-9]\d{6}\b", RegexOptions.CultureInvariant)),
        ("DrivingLicence", new Regex(@"(?i)driv(?:er'?s?|ing)\s+licen[cs]e\s*(?:no\.?|number)?\s*[:#]?\s*[A-Z0-9-]{6,}", RegexOptions.CultureInvariant)),
        ("PatientRecord", new Regex(@"(?i)\b(?:MRN|patient\s+(?:record|id|number))\s*[:#]?\s*[A-Z0-9-]{4,}", RegexOptions.CultureInvariant)),
    ];

    public ScanResult Scan(string text, int chunkSize = 60_000)
    {
        if (chunkSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkSize));

        var hits = new List<(string Type, int Start, int End)>();
        for (var start = 0; start < text.Length; start += chunkSize)
        {
            var length = Math.Min(chunkSize + Overlap, text.Length - start);
            var window = text.Substring(start, length);
            foreach (var (type, pattern) in Detectors)
            {
                foreach (Match m in pattern.Matches(window))
                {
                    if (type == "CreditCard" && !PassesLuhn(m.Value))
                        continue;
                    var absoluteStart = start + m.Index;
                    var absoluteEnd = absoluteStart + m.Length;
                    if (hits.Any(h => h.Type == type && h.Start < absoluteEnd && absoluteStart < h.End))
                        continue;
                    hits.Add((type, absoluteStart, absoluteEnd));
                }
            }
        }

        var findings = hits
            .OrderBy(h => h.Start)
            .Select(h => new Finding(h.Type, SectionAt(text, h.Start), LineAt(text, h.Start)))
            .ToList();
        return new ScanResult(findings);
    }

    private static bool PassesLuhn(string candidate)
    {
        var digits = candidate.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (digits.Length < 13)
            return false;

        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i];
            if (doubleIt)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }
            sum += d;
            doubleIt = !doubleIt;
        }
        return sum % 10 == 0;
    }

    private static int LineAt(string text, int index)
    {
        var line = 1;
        for (var i = 0; i < index; i++)
            if (text[i] == '\n') line++;
        return line;
    }

    // The nearest Markdown heading above the match, or "Document" when there is none.
    private static string SectionAt(string text, int index)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var section = "Document";
        var cursor = 0;
        while (cursor < lineStart)
        {
            var end = text.IndexOf('\n', cursor);
            if (end < 0 || end > lineStart) break;
            var line = text.Substring(cursor, end - cursor);
            if (line.StartsWith('#'))
                section = line.TrimStart('#', ' ').Trim();
            cursor = end + 1;
        }
        return section;
    }
}
