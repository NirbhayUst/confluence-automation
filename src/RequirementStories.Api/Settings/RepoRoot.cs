namespace RequirementStories.Api.Settings;

// SPEC 7.1: relative paths in settings (brain/requirements, brain) mean "under the repository root".
// The repository root is the nearest folder above the start point that contains a .sln file.
public static class RepoRoot
{
    public static string Find(string start)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(start));
        while (dir is not null)
        {
            if (dir.EnumerateFiles("*.sln").Any())
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("repository root (folder with a .sln file) not found");
    }

    public static string Resolve(string path)
    {
        if (Path.IsPathRooted(path))
            return Path.GetFullPath(path);
        return Path.GetFullPath(Path.Combine(Find(AppContext.BaseDirectory), path));
    }
}
