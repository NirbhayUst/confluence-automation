using FluentAssertions;
using RequirementStories.Infrastructure;

namespace RequirementStories.IntegrationTests;

// The prompt loader and the output writer: files come from the repository and land under the output root only.
public class FileBackedServicesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rs-files-" + Guid.NewGuid().ToString("N"));

    public FileBackedServicesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    [Fact]
    public void Prompt_library_reads_the_named_file()
    {
        File.WriteAllText(Path.Combine(_dir, "grok.md"), "consolidate");

        new FilePromptLibrary(_dir).Load("grok.md").Should().Be("consolidate");
    }

    [Fact]
    public void Missing_prompt_is_a_clear_error_naming_the_file()
    {
        var act = () => new FilePromptLibrary(_dir).Load("speckit.md");

        act.Should().Throw<FileNotFoundException>().WithMessage("*prompts/speckit.md*");
    }

    [Fact]
    public async Task Writer_creates_folders_and_returns_the_repo_relative_path()
    {
        var outputRoot = Path.Combine(_dir, "brain");

        var path = await new FileOutputWriter(outputRoot).WriteAsync(
            Path.Combine("userstories", "general", "cashpayment", "functional.md"), "# F\n", CancellationToken.None);

        path.Replace('\\', '/').Should().Be("brain/userstories/general/cashpayment/functional.md");
        File.ReadAllText(Path.Combine(outputRoot, "userstories", "general", "cashpayment", "functional.md")).Should().Be("# F\n");
    }

    [Fact]
    public async Task Writer_refuses_a_path_that_leaves_the_output_root()
    {
        var outputRoot = Path.Combine(_dir, "brain");

        var act = () => new FileOutputWriter(outputRoot).WriteAsync(Path.Combine("..", "escape.md"), "x", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        File.Exists(Path.Combine(_dir, "escape.md")).Should().BeFalse();
    }
}
