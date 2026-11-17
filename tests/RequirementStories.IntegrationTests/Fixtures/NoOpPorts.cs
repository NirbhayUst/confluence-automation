using RequirementStories.Application.Generation;
using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.IntegrationTests.Fixtures;

// Ports that must never be called in a test that only exercises recovery. Calling one fails the test loudly.
public static class Fakes
{
    public sealed class NoSource : IRequirementSource
    {
        public string Kind => "none";
        public Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
        public Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoScanner : ISensitiveDataScanner
    {
        public ScanResult Scan(string text, int chunkSize = 60_000) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoGenerator : IStoryGenerator
    {
        public Task<GenerationOutcome> GenerateAsync(SourceItem item, GenerationOptions options, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoRenderer : IMarkdownRenderer
    {
        public RenderedFile Render(StorySet set, PublicationContext context) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoPublisher : IBrainPublisher
    {
        public Task<IReadOnlyList<DocumentPublication>> PublishAsync(IReadOnlyList<DocumentFiles> documents, PublishOptions options, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoWriter : IOutputWriter
    {
        public Task<WriteResult> WriteAsync(IReadOnlyList<RenderedFile> files, string outputRoot, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }
}
