using RequirementStories.Application.Collection;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Pipeline;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;
using RequirementStories.Domain;

namespace RequirementStories.UnitTests.Fakes;

// Returns a fixed project, or throws when Fail is set.
public sealed class FakeCollector(CollectedProject? project, bool fail = false) : IConfluenceCollector
{
    public Task<CollectedProject> CollectAsync(string spaceKey, string rootFolderId, CancellationToken ct)
    {
        if (fail || project is null)
            throw new InvalidOperationException("the root folder could not be read");
        return Task.FromResult(project);
    }
}

// Blocks any text that contains the marker BLOCK-ME, so a test can choose which documents are sensitive.
public sealed class FakeScanner : ISensitiveDataScanner
{
    public const string Marker = "BLOCK-ME";

    public ScanResult Scan(string text, int chunkSize = 60_000) =>
        text.Contains(Marker, StringComparison.Ordinal)
            ? new ScanResult([new Finding("CreditCard", "Body", 1)])
            : new ScanResult([]);
}

// Replies to each headless run with the next queued result.
public sealed class FakeAgent(params HeadlessResult[] replies) : IHeadlessAgent
{
    private readonly Queue<HeadlessResult> _replies = new(replies);
    public List<string> Prompts { get; } = [];

    // The spec runs call this concurrently, so the queue and the prompt list are guarded.
    public Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct)
    {
        lock (_replies)
        {
            Prompts.Add(prompt);
            return Task.FromResult(_replies.Count > 0 ? _replies.Dequeue() : HeadlessResult.Failure("no reply queued"));
        }
    }
}

// Returns "[prompt:<name>]" so tests can see which prompt file was used.
public sealed class FakePrompts : IPromptLibrary
{
    public string Load(string name) => $"[prompt:{name}]";
}

// Keeps written files in memory, keyed by the relative path.
public sealed class MemoryWriter : IOutputWriter
{
    public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

    public Task<string> WriteAsync(string relativePath, string content, CancellationToken ct)
    {
        var key = relativePath.Replace('\\', '/');
        Files[key] = content;
        return Task.FromResult(key);
    }
}

// Keeps job snapshots in memory: the latest copy of each job.
public sealed class MemoryJobStore : IJobStore
{
    public Dictionary<string, Job> Jobs { get; } = new(StringComparer.Ordinal);

    public Task SaveAsync(Job job, CancellationToken ct)
    {
        Jobs[job.Id] = job;
        return Task.CompletedTask;
    }

    public Task<Job?> GetAsync(string id, CancellationToken ct) =>
        Task.FromResult(Jobs.TryGetValue(id, out var job) ? job : null);

    public Task<IReadOnlyList<Job>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Job>>(Jobs.Values.ToList());
}

// Parses attachments as plain text: the bytes are the text. Only the runner's attachment path uses it.
public sealed class FakeReader : IDocumentReader
{
    public Task<ParsedFile> ReadFileAsync(string path, CancellationToken ct) => throw new InvalidOperationException("unexpected call");

    public Task<ParsedFile> ParseBytesAsync(byte[] bytes, string extension, CancellationToken ct)
    {
        var text = System.Text.Encoding.UTF8.GetString(bytes);
        var parsed = new ParsedDocument(null, [new Section(string.Empty, text)], 0);
        return Task.FromResult(new ParsedFile(parsed, "hash", bytes.Length));
    }
}
