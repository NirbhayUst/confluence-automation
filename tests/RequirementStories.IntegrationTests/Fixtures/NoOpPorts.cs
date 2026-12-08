using RequirementStories.Application.Collection;
using RequirementStories.Application.Generation;
using RequirementStories.Application.Pipeline;
using RequirementStories.Application.Security;
using RequirementStories.Application.Sources;

namespace RequirementStories.IntegrationTests.Fixtures;

// Ports that must never be called in a test that only exercises recovery. Calling one fails the test loudly.
public static class Fakes
{
    public sealed class NoCollector : IConfluenceCollector
    {
        public Task<CollectedProject> CollectAsync(string spaceKey, string rootFolderId, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoScanner : ISensitiveDataScanner
    {
        public ScanResult Scan(string text, int chunkSize = 60_000) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoReader : IDocumentReader
    {
        public Task<ParsedFile> ReadFileAsync(string path, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
        public Task<ParsedFile> ParseBytesAsync(byte[] bytes, string extension, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoLlm : ILlmClient
    {
        public Task<string> CompleteAsync(string prompt, string model, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoAgent : IHeadlessAgent
    {
        public Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoPrompts : IPromptLibrary
    {
        public string Load(string name) => throw new InvalidOperationException("unexpected call");
    }

    public sealed class NoWriter : IOutputWriter
    {
        public Task<string> WriteAsync(string relativePath, string content, CancellationToken ct) => throw new InvalidOperationException("unexpected call");
    }
}
