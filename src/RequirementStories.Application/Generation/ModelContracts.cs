namespace RequirementStories.Application.Generation;

// The LLM seam for consolidation. Grok (Groq) implements it in Infrastructure; tests use a fake.
public interface ILlmClient
{
    Task<string> CompleteAsync(string prompt, string model, CancellationToken ct);
}

// The headless agent seam for the spec runs. Claude Code implements it in Infrastructure; tests use a fake.
public interface IHeadlessAgent
{
    Task<HeadlessResult> RunAsync(string prompt, CancellationToken ct);
}

public sealed record HeadlessResult(bool Ok, string Text, string? Reason)
{
    public static HeadlessResult Success(string text) => new(true, text, null);
    public static HeadlessResult Failure(string reason) => new(false, string.Empty, reason);
}
