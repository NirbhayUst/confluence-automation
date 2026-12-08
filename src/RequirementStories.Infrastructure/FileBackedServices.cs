using RequirementStories.Application.Pipeline;

namespace RequirementStories.Infrastructure;

// Loads prompts/<name> from the repository's prompts folder at run time. A missing file is a clear error.
public sealed class FilePromptLibrary(string promptsFolder) : IPromptLibrary
{
    public string Load(string name)
    {
        var path = Path.Combine(promptsFolder, name);
        if (!File.Exists(path))
            throw new FileNotFoundException($"prompt file is missing: prompts/{name}");
        return File.ReadAllText(path);
    }
}

// Writes outputs under the output root (brain/). Creates folders as needed and overwrites a previous run's file.
public sealed class FileOutputWriter(string outputRoot) : IOutputWriter
{
    public async Task<string> WriteAsync(string relativePath, string content, CancellationToken ct)
    {
        var full = Path.GetFullPath(Path.Combine(outputRoot, relativePath));
        var rootFull = Path.GetFullPath(outputRoot);
        if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("output path is outside the output root");

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, content, ct);
        return Path.GetRelativePath(Directory.GetParent(outputRoot)!.FullName, full);
    }
}
