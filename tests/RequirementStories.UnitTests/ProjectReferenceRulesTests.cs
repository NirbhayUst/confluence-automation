using System.Xml.Linq;
using FluentAssertions;

namespace RequirementStories.UnitTests;

// FR-NFR NFR-10 / SPEC 8.6: dependency direction is enforced by project references.
public class ProjectReferenceRulesTests
{
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["RequirementStories.Domain"] = [],
        ["RequirementStories.Application"] = ["RequirementStories.Domain"],
        ["RequirementStories.Parsing"] = ["RequirementStories.Application"],
        ["RequirementStories.Infrastructure"] = ["RequirementStories.Application"],
        ["RequirementStories.Api"] = ["RequirementStories.Application", "RequirementStories.Infrastructure", "RequirementStories.Parsing"],
        ["RequirementStories.UnitTests"] = ["RequirementStories.Domain", "RequirementStories.Application"],
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RequirementStories.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("solution root not found");
    }

    private static IEnumerable<string> ReferencesOf(string csproj) =>
        XDocument.Load(csproj).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value));

    [Fact]
    public void Each_project_references_only_allowed_projects()
    {
        var root = RepoRoot();
        foreach (var (project, allowed) in Allowed)
        {
            var folder = project.EndsWith("UnitTests") ? "tests" : "src";
            var csproj = Path.Combine(root, folder, project, project + ".csproj");
            File.Exists(csproj).Should().BeTrue($"{project} must exist");
            ReferencesOf(csproj).Should().BeSubsetOf(allowed, $"{project} may only reference its allowed projects");
        }
    }
}
