using RequirementStories.Application.Sources;

namespace RequirementStories.Infrastructure;

// FR-SRC-01, FR-SRC-02, FR-SRC-03: a local folder as a requirement source.
public sealed class LocalFolderSource(AllowedRootPolicy policy) : IRequirementSource
{
    // FR-SRC-03: supported file types.
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".pdf", ".md", ".txt", ".html",
    };

    public string Kind => "local";

    public Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct)
    {
        var validation = policy.Validate(query.Root);
        if (!validation.IsValid)
            throw new SourceValidationException(validation.Reason!);
        if (!Directory.Exists(query.Root))
            throw new SourceValidationException("folder does not exist");

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = query.Recursive,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
        };

        var rows = new List<SourceDescriptor>();
        foreach (var file in Directory.EnumerateFiles(query.Root, "*", options))
        {
            ct.ThrowIfCancellationRequested();
            rows.Add(Describe(query.Root, file));
        }

        IReadOnlyList<SourceDescriptor> ordered = rows.OrderBy(r => r.SourceId, StringComparer.Ordinal).ToList();
        return Task.FromResult(ordered);
    }

    public Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct) =>
        throw new NotSupportedException("GetItemAsync is implemented in Task 3 (parsing).");

    private SourceDescriptor Describe(string root, string file)
    {
        var info = new FileInfo(file);
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
        var extension = info.Extension.TrimStart('.').ToLowerInvariant();

        string? skip = null;
        if (!SupportedExtensions.Contains(info.Extension))
            skip = $"unsupported type '.{extension}'";
        else if (!policy.Validate(file).IsValid)
            skip = "link leaves the allowed roots";

        return new SourceDescriptor(
            SourceId: relative,
            RelativePath: relative,
            SizeBytes: info.Length,
            LastModified: info.LastWriteTimeUtc,
            Type: extension,
            SkipReason: skip);
    }
}
