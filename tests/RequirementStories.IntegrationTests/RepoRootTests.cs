using FluentAssertions;
using RequirementStories.Api.Settings;

namespace RequirementStories.IntegrationTests;

// SPEC 7.1, FR-SRC-01: allowed roots and the output folder are relative to the repository, not to where the process starts.
public class RepoRootTests
{
    [Fact]
    public void Repo_root_is_the_folder_with_the_solution_file()
    {
        var root = RepoRoot.Find(AppContext.BaseDirectory);

        File.Exists(Path.Combine(root, "RequirementStories.sln")).Should().BeTrue();
    }

    [Fact]
    public void Relative_settings_resolve_against_the_repo_root_regardless_of_working_directory()
    {
        var before = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(Path.GetTempPath());

            var resolved = RepoRoot.Resolve("brain/requirements");

            resolved.Should().Be(Path.Combine(RepoRoot.Find(AppContext.BaseDirectory), "brain", "requirements"));
        }
        finally
        {
            Directory.SetCurrentDirectory(before);
        }
    }
}
