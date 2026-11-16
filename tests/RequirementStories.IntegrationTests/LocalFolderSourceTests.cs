using FluentAssertions;
using RequirementStories.Application.Sources;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-SRC-01, FR-SRC-02: register and list a local folder; unsupported files are skipped with a reason.
public class LocalFolderSourceTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "rs-local-" + Guid.NewGuid().ToString("N"));
    private string Root => Path.Combine(_base, "brain", "requirements");

    public LocalFolderSourceTests()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "a.md"), "# A");
        File.WriteAllText(Path.Combine(Root, "b.pdf"), "%PDF");
        File.WriteAllText(Path.Combine(Root, "c.exe"), "MZ");
    }

    private LocalFolderSource Source() => new(new AllowedRootPolicy([Root]));

    [Fact]
    public async Task Lists_supported_and_skipped_files()
    {
        var items = await Source().ListItemsAsync(new SourceQuery(Root), CancellationToken.None);

        items.Should().HaveCount(3);
        var md = items.Single(i => i.SourceId == "a.md");
        md.Type.Should().Be("md");
        md.SizeBytes.Should().BeGreaterThan(0);
        md.LastModified.Should().BeAfter(DateTimeOffset.MinValue);
        md.SkipReason.Should().BeNull();

        var exe = items.Single(i => i.SourceId == "c.exe");
        exe.SkipReason.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Rejects_root_outside_allowed_roots()
    {
        var act = () => Source().ListItemsAsync(new SourceQuery(_base), CancellationToken.None);
        await act.Should().ThrowAsync<SourceValidationException>();
    }

    [Fact]
    public async Task Rejects_nonexistent_folder()
    {
        var act = () => Source().ListItemsAsync(new SourceQuery(Path.Combine(Root, "missing")), CancellationToken.None);
        await act.Should().ThrowAsync<SourceValidationException>();
    }

    public void Dispose()
    {
        try { Directory.Delete(_base, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
