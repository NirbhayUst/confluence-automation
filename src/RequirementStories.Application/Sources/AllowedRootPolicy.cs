namespace RequirementStories.Application.Sources;

public sealed record PathValidation(bool IsValid, string? Reason);

// FR-SRC-01, A16: a source path is valid only if its real location (symlinks resolved) is inside an allowed root.
public sealed class AllowedRootPolicy
{
    private const int MaxLinkDepth = 32;
    private readonly IReadOnlyList<string> _roots;

    public AllowedRootPolicy(IEnumerable<string> absoluteRoots) =>
        _roots = absoluteRoots.Select(r => RealPath(Normalize(r), 0)).ToList();

    public PathValidation Validate(string path)
    {
        var real = RealPath(Normalize(path), 0);
        return _roots.Any(root => IsUnder(real, root))
            ? new PathValidation(true, null)
            : new PathValidation(false, "path is outside the allowed roots");
    }

    private static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsUnder(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Resolves symlinks on the entry and on every ancestor, so a linked folder cannot hide an outside path.
    private static string RealPath(string full, int depth)
    {
        if (depth > MaxLinkDepth)
            throw new IOException("symbolic link chain too deep");

        FileSystemInfo info = Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full);
        if (info.LinkTarget is not null)
        {
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            return target is null ? full : RealPath(Normalize(target.FullName), depth + 1);
        }

        var parent = Path.GetDirectoryName(full);
        if (parent is null || parent.Equals(full, StringComparison.OrdinalIgnoreCase))
            return full;

        return Path.Combine(RealPath(parent, depth + 1), Path.GetFileName(full));
    }
}
