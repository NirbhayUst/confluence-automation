using RequirementStories.Application.Jobs;
using RequirementStories.Application.Publishing;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.UnitTests.Fakes;

public sealed class FakeRequirementSource(params SourceItem[] items) : IRequirementSource
{
    private readonly Dictionary<string, SourceItem> _items = items.ToDictionary(i => i.SourceId, StringComparer.Ordinal);

    public string Kind => "local";

    public Task<IReadOnlyList<SourceDescriptor>> ListItemsAsync(SourceQuery query, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SourceDescriptor>>(
            _items.Values.Select(i => new SourceDescriptor(i.SourceId, i.SourceId, 0, DateTimeOffset.UnixEpoch, "md", null)).ToList());

    public Task<SourceItem> GetItemAsync(string sourceId, CancellationToken ct) =>
        _items.TryGetValue(sourceId, out var item)
            ? Task.FromResult(item)
            : throw new FileNotFoundException("missing");
}

// Blocks any text containing BLOCK and reports only the type and location, as the real scanner does.
public sealed class FakeScanner : ISensitiveDataScanner
{
    public ScanResult Scan(string text, int chunkSize = 60_000) =>
        text.Contains("BLOCK", StringComparison.Ordinal)
            ? new ScanResult([new Finding("CreditCard", "Login", 1)])
            : new ScanResult([]);
}

public sealed class FakeRenderer : IMarkdownRenderer
{
    public RenderedFile Render(Domain.StorySet set, PublicationContext context) =>
        new($"userstories/{context.Area}/{context.SourceId}.md", $"rendered {context.SourceTitle}", "hash");
}

public sealed class FakeOutputWriter : IOutputWriter
{
    public List<string> Written { get; } = [];

    public Task<WriteResult> WriteAsync(IReadOnlyList<RenderedFile> files, string outputRoot, CancellationToken ct)
    {
        Written.AddRange(files.Select(f => f.RelativePath));
        return Task.FromResult(new WriteResult(files.Select(f => f.RelativePath).ToList(), []));
    }
}

public sealed class FakeBrainPublisher : IBrainPublisher
{
    public Task<IReadOnlyList<DocumentPublication>> PublishAsync(
        IReadOnlyList<DocumentFiles> documents, PublishOptions options, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DocumentPublication>>(documents.Select(d =>
            new DocumentPublication(d.SourceId, true, false, "sdd/x", "https://github.com/example/brain/pull/1", [], null)).ToList());
}

public sealed class InMemoryJobStore : IJobStore
{
    private readonly Dictionary<string, Job> _jobs = new(StringComparer.Ordinal);

    public Task SaveAsync(Job job, CancellationToken ct)
    {
        _jobs[job.Id] = job;
        return Task.CompletedTask;
    }

    public Task<Job?> GetAsync(string id, CancellationToken ct) =>
        Task.FromResult(_jobs.TryGetValue(id, out var job) ? job : null);

    public Task<IReadOnlyList<Job>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Job>>(_jobs.Values.ToList());
}
