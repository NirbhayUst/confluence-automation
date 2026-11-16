namespace RequirementStories.Application.Security;

// FR-SEC-01: scan text before any of it reaches the LLM.
public interface ISensitiveDataScanner
{
    // Returns types and locations only, never matched values.
    ScanResult Scan(string text, int chunkSize = 60_000);
}

// FR-SEC-01: a blocked document gets no generation. There is no override (FR-SEC-02).
public sealed record ScanResult(IReadOnlyList<Finding> Findings)
{
    public bool Blocked => Findings.Count > 0;
}

// FR-SEC-01: type, section and line only. The record has deliberately no field for the matched text.
public sealed record Finding(string Type, string Section, int Line);
