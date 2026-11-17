using RequirementStories.Application.Sources;

namespace RequirementStories.Infrastructure;

// FR-SRC-01, FR-SRC-02, FR-SRC-03: a local folder as a requirement source.
public sealed class LocalFolderSource(AllowedRootPolicy policy, IDocumentReader reader, string root) : IRequirementSource
{
    // FR-SRC-03: supported file types.
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".pdf", ".md", ".txt", ".html",
    };

    public string Kind => "local";

    public Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct)
    {
        var folder = ValidateRoot(query.Root);

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = query.Recursive,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
        };

        var rows = new List<SourceDescriptor>();
        foreach (var file in Directory.EnumerateFiles(folder, "*", options))
        {
            ct.ThrowIfCancellationRequested();
            rows.Add(Describe(folder, file));
        }

        IReadOnlyList<SourceDescriptor> ordered = rows.OrderBy(r => r.SourceId, StringComparer.Ordinal).ToList();
        return Task.FromResult(ordered);
    }

    // FR-PRS-01: reads one document through the parser. The location is the folder name plus the relative path,
    // so no absolute local path is written into published files.
    public async Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct)
    {
        var full = Path.GetFullPath(Path.Combine(root, sourceId));
        var validation = policy.Validate(full);
        if (!validation.IsValid)
            throw new SourceValidationException(validation.Reason!);
        if (!File.Exists(full))
            throw new SourceValidationException("document does not exist");

        var parsed = await reader.ReadFileAsync(full, ct);
        var location = Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) + "/" + sourceId.Replace('\\', '/');
        return Normalizer.Build(
            sourceId, location, "local", parsed.ContentHash, parsed.Parsed,
            Path.GetFileNameWithoutExtension(full), DateTimeOffset.UtcNow);
    }

    private string ValidateRoot(string queryRoot)
    {
        var validation = policy.Validate(queryRoot);
        if (!validation.IsValid)
            throw new SourceValidationException(validation.Reason!);
        if (!Directory.Exists(queryRoot))
            throw new SourceValidationException("folder does not exist");
        return queryRoot;
    }

    private SourceDescriptor Describe(string folder, string file)
    {
        var info = new FileInfo(file);
        var relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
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
