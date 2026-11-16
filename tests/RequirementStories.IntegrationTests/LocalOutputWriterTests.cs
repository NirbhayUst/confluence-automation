using System.Text;
using FluentAssertions;
using RequirementStories.Application.Publishing;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// FR-OUT-01, FR-OUT-03, FR-OUT-04: writes are staged and moved only when every file succeeds; unchanged files are not touched.
public class LocalOutputWriterTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "rs-out-" + Guid.NewGuid().ToString("N"));
    private string OutputRoot => Path.Combine(_base, "brain");

    private static RenderedFile File(string path, string content) =>
        new(path, content, "hash-of-" + path);

    [Fact]
    public async Task Failed_write_leaves_output_unchanged()
    {
        Directory.CreateDirectory(Path.Combine(OutputRoot, "userstories", "auth"));
        var keep = Path.Combine(OutputRoot, "userstories", "auth", "keep--00000000.md");
        await System.IO.File.WriteAllTextAsync(keep, "original");

        // The second file's path runs through the first file's name, so staging it must fail.
        var files = new List<RenderedFile>
        {
            File("userstories/auth/keep--00000000.md", "replaced"),
            File("userstories/auth/keep--00000000.md/inner.md", "blocked"),
        };

        var act = () => new LocalOutputWriter().WriteAsync(files, OutputRoot, CancellationToken.None);

        await act.Should().ThrowAsync<IOException>();
        (await System.IO.File.ReadAllTextAsync(keep)).Should().Be("original");
        Directory.GetFiles(OutputRoot, "*", SearchOption.AllDirectories).Should().ContainSingle()
            .Which.Should().Be(keep);
    }

    [Fact]
    public async Task Unchanged_content_is_not_rewritten()
    {
        var writer = new LocalOutputWriter();
        var files = new List<RenderedFile> { File("userstories/auth/login--4e1a4a3b.md", "same") };
        await writer.WriteAsync(files, OutputRoot, CancellationToken.None);
        var target = Path.Combine(OutputRoot, "userstories", "auth", "login--4e1a4a3b.md");
        var before = System.IO.File.GetLastWriteTimeUtc(target);

        var result = await writer.WriteAsync(files, OutputRoot, CancellationToken.None);

        System.IO.File.GetLastWriteTimeUtc(target).Should().Be(before);
        result.Unchanged.Should().ContainSingle().Which.Should().Be("userstories/auth/login--4e1a4a3b.md");
        result.Written.Should().BeEmpty();
    }

    [Fact]
    public async Task Writes_new_files_at_their_relative_paths()
    {
        var writer = new LocalOutputWriter();
        var result = await writer.WriteAsync(
            [File("userstories/auth/login--4e1a4a3b.md", "content")], OutputRoot, CancellationToken.None);

        var target = Path.Combine(OutputRoot, "userstories", "auth", "login--4e1a4a3b.md");
        System.IO.File.ReadAllText(target, Encoding.UTF8).Should().Be("content");
        result.Written.Should().ContainSingle();
    }

    [Fact]
    public async Task Paths_that_escape_the_output_root_are_rejected()
    {
        var act = () => new LocalOutputWriter().WriteAsync(
            [File("../outside.md", "x")], OutputRoot, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    public void Dispose()
    {
        try { Directory.Delete(_base, recursive: true); } catch (IOException) { /* best effort */ }
    }
}
