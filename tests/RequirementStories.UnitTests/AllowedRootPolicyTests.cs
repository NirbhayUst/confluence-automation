using FluentAssertions;
using RequirementStories.Application.Sources;

namespace RequirementStories.UnitTests;

// FR-SRC-01, A16: sources must stay inside allowed roots, including through symlinks.
public class AllowedRootPolicyTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "rs-policy-" + Guid.NewGuid().ToString("N"));
    private string Root => Path.Combine(_base, "brain", "requirements");

    public AllowedRootPolicyTests() => Directory.CreateDirectory(Path.Combine(Root, "sub"));

    private AllowedRootPolicy Policy() => new([Root]);

    [Fact]
    public void Rejects_path_outside_root() =>
        Policy().Validate(Path.Combine(Root, "..", "secrets.txt")).IsValid.Should().BeFalse();

    [Fact]
    public void Accepts_path_inside_root() =>
        Policy().Validate(Path.Combine(Root, "sub", "a.md")).IsValid.Should().BeTrue();

    [Fact]
    public void Rejects_symlink_inside_root_pointing_outside()
    {
        var outside = Path.Combine(_base, "outside.txt");
        File.WriteAllText(outside, "x");
        var link = Path.Combine(Root, "link.txt");
        try
        {
            File.CreateSymbolicLink(link, outside);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("symbolic links need developer mode or elevation on this machine");
        }
        Policy().Validate(link).IsValid.Should().BeFalse();
    }

    public void Dispose()
    {
        try { Directory.Delete(_base, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
