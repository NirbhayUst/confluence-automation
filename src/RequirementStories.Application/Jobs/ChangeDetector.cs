namespace RequirementStories.Application.Jobs;

// FR-TRC-02: status of a source compared with the hash last published for it.
public enum ChangeStatus
{
    New,
    Changed,
    Unchanged,
    Removed,
}

public static class ChangeDetector
{
    public static ChangeStatus Classify(string? lastPublishedHash, string? currentHash)
    {
        if (currentHash is null)
        {
            if (lastPublishedHash is null)
                throw new ArgumentException("a source needs a current hash or a last published hash");
            return ChangeStatus.Removed;
        }
        if (lastPublishedHash is null)
            return ChangeStatus.New;
        return lastPublishedHash == currentHash ? ChangeStatus.Unchanged : ChangeStatus.Changed;
    }
}

// FR-TRC-03: a removed source keeps its file; the file is marked deprecated with a note. Nothing is deleted.
public static class Deprecation
{
    private const string Note = "> Deprecated: the source document was removed. This file is kept for reference.";

    public static string Apply(string markdown)
    {
        if (markdown.Contains(Note, StringComparison.Ordinal))
            return markdown;

        var text = markdown.Replace("status: published", "status: deprecated", StringComparison.Ordinal);
        var titleStart = text.IndexOf("\n# ", StringComparison.Ordinal);
        if (titleStart < 0)
            return text + "\n" + Note + "\n";

        var titleEnd = text.IndexOf('\n', titleStart + 1);
        if (titleEnd < 0)
            return text + "\n\n" + Note + "\n";
        return text.Insert(titleEnd, "\n\n" + Note);
    }
}
